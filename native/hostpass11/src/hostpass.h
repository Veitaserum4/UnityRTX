#pragma once
// UnityRTXHostPass: D3D11 capture of the draws UnityRTX marks, for OpenRemix
// host passes. Unity issues its D3D11 calls on its render thread; the plugin
// marks a capture window there with CommandBuffer.IssuePluginEvent (begin with
// a tag per draw, end), and the hooks record the draws inside it with the
// state they were drawn with. Shaders keep their DXBC (from creation) and
// compile to SPIR-V with the standalone dxbc on first capture.
#include <d3d11_4.h>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <unordered_map>
#include <vector>

namespace urtx {

  // A shader as created: its bytecode, resource names by register (RDEF) and,
  // for a vertex shader, its input signature; the SPIR-V once compiled.
  struct ShaderResource {
    std::string name;
    uint32_t type = 0;     // D3D_SHADER_INPUT_TYPE: 0 cbuffer, 2 texture, 3 sampler
    uint32_t bindPoint = 0;
    uint32_t bindCount = 1;
    uint32_t binding = 0;  // the SPIR-V binding the compiled shader uses for it
  };
  struct ShaderInput {
    std::string semantic;
    uint32_t semanticIndex = 0;
    uint32_t reg = 0;      // v#, the SPIR-V input location
  };
  struct ShaderBinding {
    uint32_t binding = 0;
    uint32_t type = 0;     // REMIXAPI_HOST_BINDING_*
  };
  struct Shader {
    bool vertex = false;
    uint64_t hash = 0;
    std::vector<uint8_t> dxbc;
    std::vector<ShaderResource> resources;
    std::vector<ShaderInput> inputs;
    // Compiled (compile()): SPIR-V, its bindings, push constant bytes.
    bool compiled = false, failed = false;
    std::vector<uint32_t> spirv;
    std::vector<ShaderBinding> bindings;
    uint32_t pushBytes = 0;
    std::string error;
  };
  using ShaderPtr = std::shared_ptr<Shader>;

  ShaderPtr registerShader(const void *bytecode, size_t bytes, bool vertex);
  bool compile(Shader &shader);

  // An input layout's elements, as created.
  struct InputElement {
    std::string semantic;
    uint32_t semanticIndex = 0, format = 0, slot = 0, offset = 0;
  };

  // A recorded draw: everything a host pass needs, copied.
  struct ConstantBuffer {
    uint32_t slot = 0;
    std::vector<uint8_t> data;
  };
  struct VertexStream {
    uint32_t slot = 0, stride = 0;
    std::vector<uint8_t> data; // from the bound offset
  };
  struct Texture {
    uint32_t slot = 0;
    void *resource = nullptr;  // the ID3D11Resource the view shows (identity only)
    uint32_t width = 0, height = 0, format = 0;
    uint32_t depth = 1; // above 1: a volume (Texture3D)
  };
  struct Sampler {
    uint32_t slot = 0;
    D3D11_SAMPLER_DESC desc{};
  };
  struct Draw {
    uint32_t tag = 0;
    ShaderPtr vs, ps;
    std::vector<ConstantBuffer> vsConstants, psConstants;
    std::vector<InputElement> layout;
    std::vector<VertexStream> streams;
    std::vector<uint32_t> indices; // expanded to 32 bits, rebased by baseVertex
    uint32_t vertexCount = 0;
    D3D11_PRIMITIVE_TOPOLOGY topology = D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED;
    std::vector<Texture> textures;
    std::vector<Sampler> samplers;
    D3D11_VIEWPORT viewport{};
    // Render target 0's blend (OMSetBlendState): opaque, all channels without one.
    D3D11_RENDER_TARGET_BLEND_DESC blend{FALSE,
                                         D3D11_BLEND_ONE,
                                         D3D11_BLEND_ZERO,
                                         D3D11_BLEND_OP_ADD,
                                         D3D11_BLEND_ONE,
                                         D3D11_BLEND_ZERO,
                                         D3D11_BLEND_OP_ADD,
                                         D3D11_COLOR_WRITE_ENABLE_ALL};
  };

  // Capture (capture.cpp), on the render thread.
  void beginCapture(uint32_t tag);
  void endCapture();
  // The frame the open capture is of (the low 16 bits of UnityRTX's count).
  void captureFrame(uint16_t frame);
  bool capturing();
  void clearCapture(uint16_t frame); // nothing to replay (none of the marked renderers in view)
  void recordDraw(ID3D11DeviceContext *context, uint32_t indexCount, uint32_t startIndex, int32_t baseVertex,
                  uint32_t vertexCount, uint32_t startVertex, bool indexed);
  // The last finished capture's draws (copied out under the lock).
  std::vector<Draw> lastCapture();
  // The draws of `frame`'s capture, whose camera the presented frame has:
  // another frame's walls slide against the scene while the camera moves.
  // Unity's render thread may not have run it yet: waited for, briefly, then
  // the last finished one. Captures of earlier frames are let go. Below 0: the
  // last one.
  std::vector<Draw> captureOf(int frame);
  std::string report();

  // What the immediate context has bound, asked of it for each recorded draw; the
  // references are held for the State's lifetime.
  struct State {
    explicit State(ID3D11DeviceContext *context);
    ~State();
    State(const State &) = delete;
    State &operator=(const State &) = delete;
    ID3D11VertexShader *vs = nullptr;
    ID3D11PixelShader *ps = nullptr;
    ID3D11Buffer *vsCb[D3D11_COMMONSHADER_CONSTANT_BUFFER_API_SLOT_COUNT] = {};
    ID3D11Buffer *psCb[D3D11_COMMONSHADER_CONSTANT_BUFFER_API_SLOT_COUNT] = {};
    ID3D11ShaderResourceView *psSrv[32] = {};
    ID3D11SamplerState *psSampler[D3D11_COMMONSHADER_SAMPLER_SLOT_COUNT] = {};
    ID3D11InputLayout *layout = nullptr;
    ID3D11Buffer *vb[4] = {};
    UINT vbStride[4] = {}, vbOffset[4] = {};
    ID3D11Buffer *ib = nullptr;
    DXGI_FORMAT ibFormat = DXGI_FORMAT_UNKNOWN;
    UINT ibOffset = 0;
    D3D11_PRIMITIVE_TOPOLOGY topology = D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED;
    D3D11_VIEWPORT viewport{};
    ID3D11BlendState *blend = nullptr;
  };
  std::mutex &lock();

  // Objects created through the hooked device (hooks.cpp).
  ShaderPtr shaderOf(void *shader);
  const std::vector<InputElement> *layoutOf(void *layout);
  // A buffer's CPU copy: kept for constant buffers (creation data, maps,
  // updates), read back on demand for vertex and index buffers.
  bool bufferData(ID3D11DeviceContext *context, ID3D11Buffer *buffer, std::vector<uint8_t> &out);

  // Diagnostics: plugin events and draws the hooks saw.
  struct Counters {
    uint64_t begins = 0, ends = 0, windowDraws = 0, draws = 0;
  };
  Counters &counters();

  // Replay (replay.cpp): a frame's capture as OpenRemix host passes.
  bool bindRemix(HMODULE remix);
  void setFrameTexture(void *resource);                     // the texture the frame replaces
  // A second texture the frame replaces: the stand-in UnityRTX binds as
  // _GrabTexture (a GrabPass's copy of what is behind) for the draws that read it.
  void setGrabTexture(void *resource);
  // Screen effects: draws tagged kScreenTag are full-screen passes over the
  // composed frame (after the others) over all of it (frameWidth x
  // frameHeight, the capture's target), sampling a copy of it for `resource`,
  // scaled (nearest) to width x height (the game's render resolution; 0: the
  // frame's).
  constexpr uint32_t kScreenTag = 0xfffe;
  void setScreenSource(void *resource, uint32_t width, uint32_t height, uint32_t frameWidth, uint32_t frameHeight);
  void setProjection(float p22, float p23, bool reversedZ); // the capture camera's GPU projection
  // A texture's pixels (RGBA8; depth above 1: a volume's slices in order).
  void setTexture(void *resource, uint32_t width, uint32_t height, uint32_t depth, uint32_t vkFormat,
                  const void *rgba8);
  // Sampled, neither the frame nor uploaded: sizes are (width, height, depth) triples.
  int missingTextures(void **resources, int *sizes, int max);
  // Blood stains drawn over the frame: quads of (x, y, z, u, v) vertices (main
  // thread, when they change) sampling `atlas` (uploaded with setTexture), in
  // the view-projection of the frame being presented (its thread, before
  // submit; null: none this frame).
  void setStains(const float *vertices, size_t quads, void *atlas);
  void setStainView(const float rows[16]);
  // A diagnostic view of what the walls' sheet composition reads (glass.frag):
  // 0 none, 1 transmittance, 2 the walls' pixels, 3 the depths.
  void setLayersView(int view);
  int submit(int frame); // the presenting thread, before each present (captureOf): passes submitted
  std::string submitReport();

  bool install(ID3D11Device *device);
  void hookContexts(); // render thread: hook the context again if d3d11 gave it another vtable
  void log(const char *format, ...);

} // namespace urtx
