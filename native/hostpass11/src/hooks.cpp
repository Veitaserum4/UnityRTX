// Hooks on Unity's D3D11 device and immediate context. The device's creation
// calls keep what the capture needs later (shader bytecode, input layouts,
// constant buffer contents), as do the context's maps and updates; its draws
// are recorded inside a capture window.
#include "hostpass.h"
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <windows.h>

namespace urtx {
  namespace {
    std::mutex g_lock;
    std::unordered_map<void *, ShaderPtr> g_shaders;
    std::unordered_map<void *, std::vector<InputElement>> g_layouts;
    struct BufferShadow {
      D3D11_BUFFER_DESC desc{};
      std::vector<uint8_t> data;
      bool valid = false;
      void *mapped = nullptr; // a WRITE map in progress
    };
    std::unordered_map<ID3D11Buffer *, BufferShadow> g_buffers;
    FILE *g_log = nullptr;

    // Shadows are keyed by address, and a released buffer's address can come back as
    // another buffer or a texture (only buffer creation is hooked). A shadow is used
    // only while the resource is still a buffer of its size and binding.
    bool sameBuffer(ID3D11Resource *r, const BufferShadow &b) {
      D3D11_RESOURCE_DIMENSION dim = D3D11_RESOURCE_DIMENSION_UNKNOWN;
      r->GetType(&dim);
      if (dim != D3D11_RESOURCE_DIMENSION_BUFFER)
        return false;
      D3D11_BUFFER_DESC desc{};
      static_cast<ID3D11Buffer *>(r)->GetDesc(&desc);
      return desc.ByteWidth == b.desc.ByteWidth && desc.BindFlags == b.desc.BindFlags &&
             b.data.size() <= desc.ByteWidth;
    }

    // The device's vtables are d3d11's constant ones, patched in place: a call through any
    // of them reaches the hook, which forwards it to that vtable's own original.
    std::unordered_map<void **, void *[64]> g_originals;

    // Patches vtable[index] of `object` to `hook` (once per vtable), recording the original.
    void patch(void *object, unsigned index, void *hook) {
      void **vtable = *reinterpret_cast<void ***>(object);
      auto &originals = g_originals[vtable];
      if (vtable[index] == hook)
        return; // already ours
      originals[index] = vtable[index];
      DWORD old = 0;
      VirtualProtect(&vtable[index], sizeof(void *), PAGE_EXECUTE_READWRITE, &old);
      vtable[index] = hook;
      VirtualProtect(&vtable[index], sizeof(void *), old, &old);
    }
    // The original of `slot` for the vtable `self` was called through.
    template <class T> T original(void *self, unsigned slot) {
      return reinterpret_cast<T>(g_originals.at(*reinterpret_cast<void ***>(self))[slot]);
    }

    // The immediate context's vtable is part of the context, and d3d11 rewrites it as it
    // goes: the draws' slots on a flush, every slot on ClearState or when multithread
    // protection is switched. A hook written there is lost, so the context points at a
    // table of ours instead, whose other slots jump through d3d11's as it is at the call.
    // One per interface version (ID3D11DeviceContext to ID3D11DeviceContext4): the
    // runtime may implement them with distinct vtables.
    struct HookedContext {
      void *object = nullptr;
      void **theirs = nullptr, **ours = nullptr;
    };
    HookedContext g_contexts[5];

    // d3d11's own function for `slot` of a hooked context.
    template <class T> T live(void *self, unsigned slot) {
      for (const auto &c : g_contexts)
        if (c.object == self)
          return reinterpret_cast<T>(c.theirs[slot]);
      return reinterpret_cast<T>((*reinterpret_cast<void ***>(self))[slot]);
    }

    // ID3D11Device slots.
    using CreateBufferFn = HRESULT(STDMETHODCALLTYPE *)(ID3D11Device *, const D3D11_BUFFER_DESC *,
                                                        const D3D11_SUBRESOURCE_DATA *, ID3D11Buffer **);
    using CreateInputLayoutFn = HRESULT(STDMETHODCALLTYPE *)(ID3D11Device *, const D3D11_INPUT_ELEMENT_DESC *, UINT,
                                                             const void *, SIZE_T, ID3D11InputLayout **);
    using CreateVertexShaderFn = HRESULT(STDMETHODCALLTYPE *)(ID3D11Device *, const void *, SIZE_T,
                                                              ID3D11ClassLinkage *, ID3D11VertexShader **);
    using CreatePixelShaderFn = HRESULT(STDMETHODCALLTYPE *)(ID3D11Device *, const void *, SIZE_T,
                                                             ID3D11ClassLinkage *, ID3D11PixelShader **);

    // ID3D11DeviceContext slots.
    using DrawIndexedFn = void(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, UINT, UINT, INT);
    using DrawFn = void(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, UINT, UINT);
    using MapFn = HRESULT(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, ID3D11Resource *, UINT, D3D11_MAP, UINT,
                                               D3D11_MAPPED_SUBRESOURCE *);
    using UnmapFn = void(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, ID3D11Resource *, UINT);
    using DrawIndexedInstancedFn = void(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, UINT, UINT, UINT, INT, UINT);
    using DrawInstancedFn = void(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, UINT, UINT, UINT, UINT);
    using UpdateSubresourceFn = void(STDMETHODCALLTYPE *)(ID3D11DeviceContext *, ID3D11Resource *, UINT,
                                                          const D3D11_BOX *, const void *, UINT, UINT);

    Counters g_counters;
    // Counts a draw (diagnostics); true when it is to be recorded.
    bool counted() {
      const bool window = capturing();
      ++g_counters.draws;
      if (window)
        ++g_counters.windowDraws;
      return window;
    }

    HRESULT STDMETHODCALLTYPE hCreateBuffer(ID3D11Device *d, const D3D11_BUFFER_DESC *desc,
                                            const D3D11_SUBRESOURCE_DATA *init, ID3D11Buffer **out) {
      HRESULT hr = original<CreateBufferFn>(d, 3)(d, desc, init, out);
      if (SUCCEEDED(hr) && out && *out && desc && !(desc->BindFlags & D3D11_BIND_CONSTANT_BUFFER)) {
        // The address may be a released buffer's; its shadow is not this buffer's.
        std::lock_guard l(g_lock);
        g_buffers.erase(*out);
      } else if (SUCCEEDED(hr) && out && *out && desc) {
        std::lock_guard l(g_lock);
        auto &b = g_buffers[*out];
        b = {};
        b.desc = *desc;
        b.data.assign(desc->ByteWidth, 0);
        if (init && init->pSysMem)
          std::memcpy(b.data.data(), init->pSysMem, desc->ByteWidth);
        b.valid = true;
      }
      return hr;
    }
    HRESULT STDMETHODCALLTYPE hCreateInputLayout(ID3D11Device *d, const D3D11_INPUT_ELEMENT_DESC *elements, UINT count,
                                                 const void *code, SIZE_T bytes, ID3D11InputLayout **out) {
      HRESULT hr = original<CreateInputLayoutFn>(d, 11)(d, elements, count, code, bytes, out);
      if (SUCCEEDED(hr) && out && *out) {
        std::vector<InputElement> layout;
        uint32_t offsets[D3D11_IA_VERTEX_INPUT_RESOURCE_SLOT_COUNT] = {};
        for (UINT i = 0; i < count; ++i) {
          InputElement e;
          e.semantic = elements[i].SemanticName ? elements[i].SemanticName : "";
          e.semanticIndex = elements[i].SemanticIndex;
          e.format = elements[i].Format;
          e.slot = elements[i].InputSlot;
          e.offset = elements[i].AlignedByteOffset == D3D11_APPEND_ALIGNED_ELEMENT ? offsets[e.slot]
                                                                                   : elements[i].AlignedByteOffset;
          // Formats Unity's meshes use: 32-bit floats, 8-bit and 16-bit normalized.
          uint32_t size = 0;
          switch (elements[i].Format) {
          case DXGI_FORMAT_R32G32B32A32_FLOAT: size = 16; break;
          case DXGI_FORMAT_R32G32B32_FLOAT: size = 12; break;
          case DXGI_FORMAT_R32G32_FLOAT: case DXGI_FORMAT_R16G16B16A16_FLOAT: case DXGI_FORMAT_R16G16B16A16_UNORM:
          case DXGI_FORMAT_R16G16B16A16_SNORM: size = 8; break;
          default: size = 4; break;
          }
          offsets[e.slot] = e.offset + size;
          layout.push_back(std::move(e));
        }
        std::lock_guard l(g_lock);
        g_layouts[*out] = std::move(layout);
      }
      return hr;
    }
    HRESULT STDMETHODCALLTYPE hCreateVertexShader(ID3D11Device *d, const void *code, SIZE_T bytes,
                                                  ID3D11ClassLinkage *linkage, ID3D11VertexShader **out) {
      HRESULT hr = original<CreateVertexShaderFn>(d, 12)(d, code, bytes, linkage, out);
      if (SUCCEEDED(hr) && out && *out) {
        auto shader = registerShader(code, bytes, true);
        std::lock_guard l(g_lock);
        g_shaders[*out] = shader;
      }
      return hr;
    }
    HRESULT STDMETHODCALLTYPE hCreatePixelShader(ID3D11Device *d, const void *code, SIZE_T bytes,
                                                 ID3D11ClassLinkage *linkage, ID3D11PixelShader **out) {
      HRESULT hr = original<CreatePixelShaderFn>(d, 15)(d, code, bytes, linkage, out);
      if (SUCCEEDED(hr) && out && *out) {
        auto shader = registerShader(code, bytes, false);
        std::lock_guard l(g_lock);
        g_shaders[*out] = shader;
      }
      return hr;
    }

    HRESULT STDMETHODCALLTYPE hMap(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub, D3D11_MAP type, UINT flags,
                                   D3D11_MAPPED_SUBRESOURCE *mapped) {
      HRESULT hr = live<MapFn>(c, 14)(c, r, sub, type, flags, mapped);
      if (SUCCEEDED(hr) && mapped && type != D3D11_MAP_READ) {
        std::lock_guard l(g_lock);
        auto it = g_buffers.find(reinterpret_cast<ID3D11Buffer *>(r));
        if (it != g_buffers.end()) {
          if (sameBuffer(r, it->second))
            it->second.mapped = mapped->pData;
          else
            g_buffers.erase(it);
        }
      }
      return hr;
    }
    void STDMETHODCALLTYPE hUnmap(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub) {
      {
        std::lock_guard l(g_lock);
        auto it = g_buffers.find(reinterpret_cast<ID3D11Buffer *>(r));
        if (it != g_buffers.end() && it->second.mapped) {
          auto &b = it->second;
          if (b.desc.BindFlags & D3D11_BIND_CONSTANT_BUFFER) {
            std::memcpy(b.data.data(), b.mapped, b.data.size());
            b.valid = true;
          } else {
            b.valid = false; // read back again when a capture needs it
          }
          b.mapped = nullptr;
        }
      }
      live<UnmapFn>(c, 15)(c, r, sub);
    }
    void STDMETHODCALLTYPE hUpdateSubresource(ID3D11DeviceContext *c, ID3D11Resource *r, UINT sub, const D3D11_BOX *box,
                                              const void *data, UINT rowPitch, UINT depthPitch) {
      live<UpdateSubresourceFn>(c, 48)(c, r, sub, box, data, rowPitch, depthPitch);
      std::lock_guard l(g_lock);
      auto it = g_buffers.find(reinterpret_cast<ID3D11Buffer *>(r));
      if (it == g_buffers.end() || !data)
        return;
      if (!sameBuffer(r, it->second)) {
        g_buffers.erase(it);
        return;
      }
      auto &b = it->second;
      if (b.desc.BindFlags & D3D11_BIND_CONSTANT_BUFFER) {
        const uint32_t from = box ? box->left : 0, to = box ? box->right : uint32_t(b.data.size());
        if (to <= b.data.size() && from < to)
          std::memcpy(b.data.data() + from, data, to - from);
        b.valid = true;
      } else {
        b.valid = false;
      }
    }
    void STDMETHODCALLTYPE hDrawIndexed(ID3D11DeviceContext *c, UINT count, UINT start, INT base) {
      if (counted())
        recordDraw(c, count, start, base, 0, 0, true);
      live<DrawIndexedFn>(c, 12)(c, count, start, base);
    }
    void STDMETHODCALLTYPE hDraw(ID3D11DeviceContext *c, UINT count, UINT start) {
      if (counted())
        recordDraw(c, 0, 0, 0, count, start, false);
      live<DrawFn>(c, 13)(c, count, start);
    }
    void STDMETHODCALLTYPE hDrawIndexedInstanced(ID3D11DeviceContext *c, UINT count, UINT instances, UINT start, INT base,
                                                 UINT startInstance) {
      if (counted() && instances == 1)
        recordDraw(c, count, start, base, 0, 0, true);
      live<DrawIndexedInstancedFn>(c, 20)(c, count, instances, start, base, startInstance);
    }
    void STDMETHODCALLTYPE hDrawInstanced(ID3D11DeviceContext *c, UINT count, UINT instances, UINT start,
                                          UINT startInstance) {
      if (counted() && instances == 1)
        recordDraw(c, 0, 0, 0, count, start, false);
      live<DrawInstancedFn>(c, 21)(c, count, instances, start, startInstance);
    }

    // The table of ours for a context vtable of d3d11's (made once per vtable).
    void **tableFor(void **theirs) {
      static std::unordered_map<void **, void **> tables;
      auto &ours = tables[theirs];
      if (ours)
        return ours;
      // More slots than ID3D11DeviceContext4 has; the spare ones are never called.
      constexpr size_t kSlots = 256, kThunk = 16, kPage = 4096;
      static_assert(kSlots * sizeof(void *) <= kPage && kSlots * kThunk <= kPage);
      auto *memory = static_cast<uint8_t *>(VirtualAlloc(nullptr, 2 * kPage, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE));
      if (!memory)
        return nullptr;
      auto **table = reinterpret_cast<void **>(memory);
      for (size_t i = 0; i < kSlots; ++i) {
        // mov rax, &theirs[i]; jmp [rax]
        uint8_t *thunk = memory + kPage + i * kThunk;
        void **slot = &theirs[i];
        thunk[0] = 0x48;
        thunk[1] = 0xb8;
        std::memcpy(thunk + 2, &slot, sizeof(slot));
        thunk[10] = 0xff;
        thunk[11] = 0x20;
        table[i] = thunk;
      }
      table[12] = reinterpret_cast<void *>(&hDrawIndexed);
      table[13] = reinterpret_cast<void *>(&hDraw);
      table[14] = reinterpret_cast<void *>(&hMap);
      table[15] = reinterpret_cast<void *>(&hUnmap);
      table[20] = reinterpret_cast<void *>(&hDrawIndexedInstanced);
      table[21] = reinterpret_cast<void *>(&hDrawInstanced);
      table[48] = reinterpret_cast<void *>(&hUpdateSubresource);
      DWORD old = 0;
      if (!VirtualProtect(memory + kPage, kPage, PAGE_EXECUTE_READ, &old)) {
        VirtualFree(memory, 0, MEM_RELEASE);
        return nullptr;
      }
      return ours = table;
    }
  } // namespace

  Counters &counters() { return g_counters; }
  std::mutex &lock() { return g_lock; }

  ShaderPtr shaderOf(void *shader) {
    std::lock_guard l(g_lock);
    auto it = g_shaders.find(shader);
    return it == g_shaders.end() ? nullptr : it->second;
  }
  const std::vector<InputElement> *layoutOf(void *layout) {
    std::lock_guard l(g_lock);
    auto it = g_layouts.find(layout);
    return it == g_layouts.end() ? nullptr : &it->second;
  }

  bool bufferData(ID3D11DeviceContext *context, ID3D11Buffer *buffer, std::vector<uint8_t> &out) {
    if (!buffer)
      return false;
    {
      std::lock_guard l(g_lock);
      auto it = g_buffers.find(buffer);
      if (it != g_buffers.end() && it->second.valid) {
        out = it->second.data;
        return true;
      }
    }
    // Read back through a staging copy (once, until the buffer changes).
    D3D11_BUFFER_DESC desc{};
    buffer->GetDesc(&desc);
    ID3D11Device *device = nullptr;
    buffer->GetDevice(&device);
    if (!device)
      return false;
    D3D11_BUFFER_DESC staging{desc.ByteWidth, D3D11_USAGE_STAGING, 0, D3D11_CPU_ACCESS_READ, 0, 0};
    ID3D11Buffer *copy = nullptr;
    HRESULT hr = original<CreateBufferFn>(device, 3)(device, &staging, nullptr, &copy);
    device->Release();
    if (FAILED(hr) || !copy)
      return false;
    context->CopyResource(copy, buffer); // not hooked
    D3D11_MAPPED_SUBRESOURCE mapped{};
    bool ok = SUCCEEDED(live<MapFn>(context, 14)(context, copy, 0, D3D11_MAP_READ, 0, &mapped));
    if (ok) {
      out.assign(static_cast<const uint8_t *>(mapped.pData), static_cast<const uint8_t *>(mapped.pData) + desc.ByteWidth);
      live<UnmapFn>(context, 15)(context, copy, 0);
      std::lock_guard l(g_lock);
      auto &b = g_buffers[buffer];
      b.desc = desc;
      b.data = out;
      b.valid = true;
    }
    copy->Release();
    return ok;
  }

  namespace {
    // The module a code address belongs to (diagnostics).
    std::string moduleOf(void *address) {
      HMODULE module = nullptr;
      char name[MAX_PATH] = "?";
      if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                             static_cast<LPCSTR>(address), &module))
        GetModuleFileNameA(module, name, MAX_PATH);
      return name;
    }
  } // namespace

  void hookContexts() {
    for (auto &c : g_contexts) {
      if (!c.object)
        continue;
      void **&vtable = *reinterpret_cast<void ***>(c.object);
      if (vtable == c.ours)
        continue;
      const bool again = c.ours != nullptr;
      void **ours = tableFor(vtable);
      if (!ours)
        continue;
      static int logged = 0;
      if (logged++ < 16)
        log("context %p %s vtable %p: DrawIndexed %p in %s", c.object, again ? "changed to" : "had", vtable, vtable[12],
            moduleOf(vtable[12]).c_str());
      c.theirs = vtable;
      c.ours = ours;
      vtable = ours;
      if (again) {
        // Maps and updates since the change went unseen: every buffer is read back.
        std::lock_guard l(g_lock);
        for (auto &b : g_buffers) {
          b.second.valid = false;
          b.second.mapped = nullptr;
        }
      }
    }
  }

  bool install(ID3D11Device *device) {
    if (!device)
      return false;
    ID3D11DeviceContext *context = nullptr;
    device->GetImmediateContext(&context);
    if (!context)
      return false;
    // Every interface version of the device and the immediate context: the
    // runtime may implement them with distinct vtables, and Unity calls
    // through a newer one than GetImmediateContext's.
    void *devices[6] = {device};
    const IID deviceIids[] = {__uuidof(ID3D11Device1), __uuidof(ID3D11Device2), __uuidof(ID3D11Device3),
                              __uuidof(ID3D11Device4), __uuidof(ID3D11Device5)};
    for (int i = 0; i < 5; ++i)
      if (SUCCEEDED(device->QueryInterface(deviceIids[i], &devices[i + 1])))
        static_cast<IUnknown *>(devices[i + 1])->Release(); // the pointers only identify the interfaces
    void *contexts[5] = {context};
    const IID contextIids[] = {__uuidof(ID3D11DeviceContext1), __uuidof(ID3D11DeviceContext2),
                               __uuidof(ID3D11DeviceContext3), __uuidof(ID3D11DeviceContext4)};
    for (int i = 0; i < 4; ++i)
      if (SUCCEEDED(context->QueryInterface(contextIids[i], &contexts[i + 1])))
        static_cast<IUnknown *>(contexts[i + 1])->Release();
    context->Release(); // Unity owns it
    for (void *d : devices) {
      if (!d)
        continue;
      log("device interface %p vtable %p", d, *reinterpret_cast<void **>(d));
      // ID3D11Device: 3 CreateBuffer, 11 CreateInputLayout, 12 CreateVertexShader, 15 CreatePixelShader.
      patch(d, 3, reinterpret_cast<void *>(&hCreateBuffer));
      patch(d, 11, reinterpret_cast<void *>(&hCreateInputLayout));
      patch(d, 12, reinterpret_cast<void *>(&hCreateVertexShader));
      patch(d, 15, reinterpret_cast<void *>(&hCreatePixelShader));
    }
    size_t hooked = 0;
    for (void *c : contexts) {
      bool known = !c;
      for (size_t i = 0; i < hooked; ++i)
        known |= g_contexts[i].object == c;
      if (!known)
        g_contexts[hooked++].object = c;
    }
    hookContexts();
    log("installed on device %p, immediate context %p (%zu interface pointers)", device, context, hooked);
    return true;
  }

  void log(const char *format, ...) {
    if (!g_log) {
      // Beside this DLL (the plugin folder), not in the game's working directory.
      HMODULE self = nullptr;
      wchar_t path[MAX_PATH] = L"UnityRTXHostPass.log";
      if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                             reinterpret_cast<LPCWSTR>(&log), &self)) {
        const DWORD n = GetModuleFileNameW(self, path, MAX_PATH);
        if (n && n < MAX_PATH - 4) {
          wchar_t *dot = wcsrchr(path, L'.');
          if (dot)
            wcscpy(dot, L".log");
        }
      }
      g_log = _wfopen(path, L"w");
    }
    if (!g_log)
      return;
    va_list args;
    va_start(args, format);
    std::vfprintf(g_log, format, args);
    va_end(args);
    std::fputc('\n', g_log);
    std::fflush(g_log);
  }

} // namespace urtx
