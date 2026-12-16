#version 450
// A blood stain as stain.frag draws it, on OpenRemix's surface paint
// (REMIXAPI_HOST_TARGET_SURFACE_PAINT_EXT) instead of the frame: glass, water,
// fog and particles are composed over the stained surface.
//
// The paint and the opaque surfaces' depth share their pixels and jitter, so
// the depth at the fragment's own pixel is the surface it would stain: no
// neighbours to look at, and a tolerance for the stain's lift off its surface
// and rounding alone.
layout(binding = 0) uniform sampler2D splatter;    // the atlas, as Unity samples it
layout(binding = 1) uniform sampler2D opaqueDepth; // of the first surface that is not a sheet
layout(location = 0) in vec2 atlas;
layout(location = 1) in vec3 clip;
layout(location = 0) out vec4 color;
void main() {
  const float stain = clip.z; // the distance along the camera's axis
  const float tolerance = stain * 0.004 + 0.02 + fwidth(stain);
  if (texture(splatter, atlas).a < 0.999)
    discard;
  if (abs(texelFetch(opaqueDepth, ivec2(gl_FragCoord.xy), 0).r - stain) > tolerance)
    discard;
  color = vec4(1, 0, 0, 1);
}
