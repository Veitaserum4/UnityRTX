// The capture window: draws between beginCapture and endCapture are recorded
// with the state they were drawn with, copied (constant buffers, the vertex
// and index data they read, the textures' identities and sampler states).
#include "hostpass.h"
#include <algorithm>
#include <chrono>
#include <condition_variable>
#include <cstdio>
#include <cstring>
#include <deque>
#include <iterator>

namespace urtx {
  namespace {
    bool g_capturing = false;
    uint32_t g_tag = 0;
    std::vector<Draw> g_draws;
    uint64_t g_captures = 0;
    // The finished captures from the last presented frame's on, in the order
    // they finished; Unity can be several frames ahead of the presenting thread.
    struct Capture {
      uint16_t frame = 0;
      std::vector<Draw> draws;
    };
    constexpr size_t kMaxCaptures = 32;
    constexpr auto kCaptureWait = std::chrono::milliseconds(16);
    std::deque<Capture> g_finished;
    std::condition_variable g_finishedOne;
    uint16_t g_frame = 0;
    uint64_t g_waited = 0, g_missed = 0; // presents that waited for their capture, and went without

    void finish(uint16_t frame, std::vector<Draw> &&draws) { // under the lock
      g_finished.push_back({frame, std::move(draws)});
      if (g_finished.size() > kMaxCaptures)
        g_finished.pop_front();
      g_finishedOne.notify_all();
    }

    std::vector<ConstantBuffer> constants(ID3D11DeviceContext *context, ID3D11Buffer *const *bound,
                                          const ShaderPtr &shader) {
      std::vector<ConstantBuffer> out;
      if (!shader)
        return out;
      for (const auto &r : shader->resources) {
        if (r.type != 0 || r.bindPoint >= D3D11_COMMONSHADER_CONSTANT_BUFFER_API_SLOT_COUNT || !bound[r.bindPoint])
          continue;
        ConstantBuffer cb;
        cb.slot = r.bindPoint;
        if (bufferData(context, bound[r.bindPoint], cb.data))
          out.push_back(std::move(cb));
      }
      return out;
    }
  } // namespace

  State::State(ID3D11DeviceContext *context) {
    context->VSGetShader(&vs, nullptr, nullptr);
    context->PSGetShader(&ps, nullptr, nullptr);
    context->VSGetConstantBuffers(0, UINT(std::size(vsCb)), vsCb);
    context->PSGetConstantBuffers(0, UINT(std::size(psCb)), psCb);
    context->PSGetShaderResources(0, UINT(std::size(psSrv)), psSrv);
    context->PSGetSamplers(0, UINT(std::size(psSampler)), psSampler);
    context->IAGetInputLayout(&layout);
    context->IAGetVertexBuffers(0, UINT(std::size(vb)), vb, vbStride, vbOffset);
    context->IAGetIndexBuffer(&ib, &ibFormat, &ibOffset);
    context->IAGetPrimitiveTopology(&topology);
    UINT viewports = 1;
    context->RSGetViewports(&viewports, &viewport);
    context->OMGetBlendState(&blend, nullptr, nullptr);
  }
  State::~State() {
    auto release = [](auto &... objects) { ((objects ? void(objects->Release()) : void()), ...); };
    release(vs, ps, layout, ib, blend);
    for (auto *b : vsCb)
      release(b);
    for (auto *b : psCb)
      release(b);
    for (auto *v : psSrv)
      release(v);
    for (auto *s : psSampler)
      release(s);
    for (auto *b : vb)
      release(b);
  }

  void beginCapture(uint32_t tag) {
    ++counters().begins;
    hookContexts();
    std::lock_guard l(lock());
    if (!g_capturing)
      g_draws.clear();
    g_capturing = true;
    g_tag = tag;
  }
  void endCapture() {
    ++counters().ends;
    std::lock_guard l(lock());
    if (!g_capturing) {
      finish(g_frame, {});
      return;
    }
    g_capturing = false;
    // A window opens only for renderers in view: window after window without a draw means
    // the hooks don't see Unity's.
    constexpr uint64_t kEmptyWindows = 300;
    static uint64_t seen = 0, empty = 0;
    empty = counters().windowDraws == seen ? empty + 1 : 0;
    seen = counters().windowDraws;
    if (empty == kEmptyWindows)
      log("no draw reached the hooks in %llu capture windows in a row", (unsigned long long)empty);
    finish(g_frame, std::move(g_draws));
    g_draws.clear();
    ++g_captures;
  }
  void captureFrame(uint16_t frame) {
    std::lock_guard l(lock());
    g_frame = frame;
  }
  bool capturing() { return g_capturing; }
  void clearCapture(uint16_t frame) {
    std::lock_guard l(lock());
    finish(frame, {});
  }

  void recordDraw(ID3D11DeviceContext *context, uint32_t indexCount, uint32_t startIndex, int32_t baseVertex,
                  uint32_t vertexCount, uint32_t startVertex, bool indexed) {
    const State s(context);
    Draw d;
    d.tag = g_tag;
    d.vs = shaderOf(s.vs);
    d.ps = shaderOf(s.ps);
    if (!d.vs || !d.ps) {
      log("draw tag %u: shaders created before the hooks (vs %p ps %p); skipped", g_tag, s.vs, s.ps);
      return;
    }
    d.topology = s.topology;
    d.viewport = s.viewport;
    if (s.blend) {
      D3D11_BLEND_DESC desc{};
      s.blend->GetDesc(&desc);
      d.blend = desc.RenderTarget[0];
    }
    d.vsConstants = constants(context, s.vsCb, d.vs);
    d.psConstants = constants(context, s.psCb, d.ps);
    if (const auto *layout = layoutOf(s.layout))
      d.layout = *layout;
    // The vertices the draw reads: indices rebased to the first vertex used.
    uint32_t first = startVertex, last = startVertex + vertexCount;
    if (indexed) {
      std::vector<uint8_t> ib;
      if (!bufferData(context, s.ib, ib))
        return;
      const bool wide = s.ibFormat == DXGI_FORMAT_R32_UINT;
      const size_t stride = wide ? 4 : 2, from = s.ibOffset + size_t(startIndex) * stride;
      if (from + size_t(indexCount) * stride > ib.size())
        return;
      d.indices.resize(indexCount);
      first = UINT32_MAX;
      last = 0;
      for (uint32_t i = 0; i < indexCount; ++i) {
        uint32_t v = 0;
        std::memcpy(&v, ib.data() + from + i * stride, stride);
        v = uint32_t(int64_t(v) + baseVertex);
        d.indices[i] = v;
        first = std::min(first, v);
        last = std::max(last, v + 1);
      }
      for (auto &i : d.indices)
        i -= first;
    } else {
      d.indices.resize(vertexCount);
      for (uint32_t i = 0; i < vertexCount; ++i)
        d.indices[i] = i;
    }
    d.vertexCount = last > first ? last - first : 0;
    for (uint32_t slot = 0; slot < 4; ++slot) {
      if (!s.vb[slot])
        continue;
      std::vector<uint8_t> vb;
      if (!bufferData(context, s.vb[slot], vb))
        continue;
      if (!s.vbStride[slot]) {
        // Stride 0: every vertex reads the same values (Unity binds one for attributes the
        // mesh lacks, a white COLOR): repeated per vertex, kConstantStride bytes each.
        constexpr uint32_t kConstantStride = 32;
        VertexStream stream;
        stream.slot = slot;
        stream.stride = kConstantStride;
        uint8_t element[kConstantStride] = {};
        const size_t from = s.vbOffset[slot];
        if (from < vb.size())
          std::memcpy(element, vb.data() + from, std::min<size_t>(kConstantStride, vb.size() - from));
        stream.data.resize(size_t(d.vertexCount) * kConstantStride);
        for (uint32_t v = 0; v < d.vertexCount; ++v)
          std::memcpy(stream.data.data() + size_t(v) * kConstantStride, element, kConstantStride);
        d.streams.push_back(std::move(stream));
        continue;
      }
      VertexStream stream;
      stream.slot = slot;
      stream.stride = s.vbStride[slot];
      const size_t from = s.vbOffset[slot] + size_t(first) * stream.stride,
                   to = from + size_t(d.vertexCount) * stream.stride;
      if (to > vb.size())
        continue;
      stream.data.assign(vb.begin() + from, vb.begin() + to);
      d.streams.push_back(std::move(stream));
    }
    for (const auto &r : d.ps->resources) {
      if (r.type == 2 && r.bindPoint < 32 && s.psSrv[r.bindPoint]) {
        Texture t;
        t.slot = r.bindPoint;
        ID3D11Resource *resource = nullptr;
        s.psSrv[r.bindPoint]->GetResource(&resource);
        if (resource) {
          t.resource = resource;
          ID3D11Texture2D *texture = nullptr;
          if (SUCCEEDED(resource->QueryInterface(__uuidof(ID3D11Texture2D), reinterpret_cast<void **>(&texture)))) {
            D3D11_TEXTURE2D_DESC desc{};
            texture->GetDesc(&desc);
            t.width = desc.Width;
            t.height = desc.Height;
            t.format = desc.Format;
            texture->Release();
          } else {
            ID3D11Texture3D *volume = nullptr;
            if (SUCCEEDED(resource->QueryInterface(__uuidof(ID3D11Texture3D), reinterpret_cast<void **>(&volume)))) {
              D3D11_TEXTURE3D_DESC desc{};
              volume->GetDesc(&desc);
              t.width = desc.Width;
              t.height = desc.Height;
              t.depth = desc.Depth;
              t.format = desc.Format;
              volume->Release();
            }
          }
          resource->Release();
        }
        d.textures.push_back(t);
      } else if (r.type == 3 && r.bindPoint < D3D11_COMMONSHADER_SAMPLER_SLOT_COUNT && s.psSampler[r.bindPoint]) {
        Sampler sm;
        sm.slot = r.bindPoint;
        s.psSampler[r.bindPoint]->GetDesc(&sm.desc);
        d.samplers.push_back(sm);
      }
    }
    compile(*d.vs);
    compile(*d.ps);
    std::lock_guard l(lock());
    g_draws.push_back(std::move(d));
  }

  std::vector<Draw> lastCapture() {
    std::lock_guard l(lock());
    return g_finished.empty() ? std::vector<Draw>() : g_finished.back().draws;
  }

  std::vector<Draw> captureOf(int frame) {
    if (frame < 0)
      return lastCapture();
    const auto wanted = uint16_t(frame);
    std::unique_lock l(lock());
    const Capture *found = nullptr;
    auto find = [&] {
      for (const auto &c : g_finished)
        if (c.frame == wanted)
          found = &c;
      return found != nullptr;
    };
    if (!find()) {
      ++g_waited;
      if (!g_finishedOne.wait_for(l, kCaptureWait, find))
        ++g_missed;
    }
    if (!found)
      return g_finished.empty() ? std::vector<Draw>() : g_finished.back().draws;
    auto draws = found->draws;
    std::erase_if(g_finished, [&](const Capture &c) { return int16_t(uint16_t(c.frame - wanted)) < 0; });
    return draws;
  }

  std::string report() {
    std::lock_guard l(lock());
    static const std::vector<Draw> none;
    const auto &last = g_finished.empty() ? none : g_finished.back().draws;
    std::string out;
    char line[512];
    const auto &c = counters();
    std::snprintf(line, sizeof(line),
                  "%llu captures; the last: %zu draws | events: %llu begins, %llu ends | draws in the window: %llu, "
                  "all draws: %llu | presents that waited for their frame's capture %llu, went without it %llu\n",
                  (unsigned long long)g_captures, last.size(), (unsigned long long)c.begins,
                  (unsigned long long)c.ends, (unsigned long long)c.windowDraws, (unsigned long long)c.draws,
                  (unsigned long long)g_waited, (unsigned long long)g_missed);
    out += line;
    for (const auto &d : last) {
      std::snprintf(line, sizeof(line),
                    "draw tag %u: vs %016llx (%s, %zu bytes SPIR-V) ps %016llx (%s, %zu bytes), %zu indices, %u vertices, "
                    "%zu streams, topology %d, viewport %.0fx%.0f, blend %d (%d %d %d, mask %d)\n",
                    d.tag, (unsigned long long)d.vs->hash, d.vs->compiled ? "compiled" : d.vs->error.c_str(),
                    d.vs->spirv.size() * 4, (unsigned long long)d.ps->hash,
                    d.ps->compiled ? "compiled" : d.ps->error.c_str(), d.ps->spirv.size() * 4, d.indices.size(),
                    d.vertexCount, d.streams.size(), int(d.topology), d.viewport.Width, d.viewport.Height,
                    int(d.blend.BlendEnable), int(d.blend.SrcBlend), int(d.blend.DestBlend), int(d.blend.BlendOp),
                    int(d.blend.RenderTargetWriteMask));
      out += line;
      for (const auto *shader : {d.vs.get(), d.ps.get()})
        for (const auto &r : shader->resources) {
          std::snprintf(line, sizeof(line), "  %s %s %s register %u -> binding %u\n", shader->vertex ? "vs" : "ps",
                        r.type == 0 ? "cbuffer" : r.type == 2 ? "texture" : r.type == 3 ? "sampler" : "other",
                        r.name.c_str(), r.bindPoint, r.binding);
          out += line;
        }
      for (const auto &cb : d.vsConstants) {
        std::snprintf(line, sizeof(line), "  vs constants slot %u: %zu bytes\n", cb.slot, cb.data.size());
        out += line;
      }
      for (const auto &cb : d.psConstants) {
        std::snprintf(line, sizeof(line), "  ps constants slot %u: %zu bytes\n", cb.slot, cb.data.size());
        out += line;
      }
      for (const auto &t : d.textures) {
        std::snprintf(line, sizeof(line), "  texture slot %u: %ux%u format %u\n", t.slot, t.width, t.height, t.format);
        out += line;
      }
      for (const auto &e : d.layout) {
        std::snprintf(line, sizeof(line), "  input %s%u format %u slot %u offset %u\n", e.semantic.c_str(),
                      e.semanticIndex, e.format, e.slot, e.offset);
        out += line;
      }
      for (const auto &in : d.vs->inputs) {
        std::snprintf(line, sizeof(line), "  vs reads %s%u at location %u\n", in.semantic.c_str(), in.semanticIndex,
                      in.reg);
        out += line;
      }
    }
    return out;
  }

} // namespace urtx
