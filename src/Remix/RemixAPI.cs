using System;
using System.IO;
using System.Runtime.InteropServices;

namespace UnityRemix
{
    /// <summary>
    /// P/Invoke bindings for Remix C API.
    /// Targets openremix's API 0.1003.
    /// </summary>
    public static partial class RemixAPI
    {
        #region Version Constants
        
        public const uint REMIXAPI_VERSION_MAJOR = 0;
        public const uint REMIXAPI_VERSION_MINOR = 1003;
        public const uint REMIXAPI_VERSION_PATCH = 0;

        private const uint LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR = 0x00000100;
        private const uint LOAD_LIBRARY_SEARCH_DEFAULT_DIRS = 0x00001000;
        private const int MAX_PATH = 260;
        
        public static ulong REMIXAPI_VERSION_MAKE(uint major, uint minor, uint patch)
        {
            return ((ulong)major << 48) | ((ulong)minor << 16) | (ulong)patch;
        }
        
        #endregion

        #region Enums

        // Boolean type for C interop
        public enum remixapi_Bool : int
        {
            False = 0,
            True = 1
        }

        public enum remixapi_UIState : int
        {
            REMIXAPI_UI_STATE_NONE = 0,
            REMIXAPI_UI_STATE_BASIC = 1,
            REMIXAPI_UI_STATE_ADVANCED = 2
        }

        public enum remixapi_ErrorCode : int
        {
            REMIXAPI_ERROR_CODE_SUCCESS = 0,
            REMIXAPI_ERROR_CODE_GENERAL_FAILURE = 1,
            REMIXAPI_ERROR_CODE_LOAD_LIBRARY_FAILURE = 2,
            REMIXAPI_ERROR_CODE_INVALID_ARGUMENTS = 3,
            REMIXAPI_ERROR_CODE_GET_PROC_ADDRESS_FAILURE = 4,
            REMIXAPI_ERROR_CODE_ALREADY_EXISTS = 5,
            REMIXAPI_ERROR_CODE_REGISTERING_NON_REMIX_D3D9_DEVICE = 6,
            REMIXAPI_ERROR_CODE_REMIX_DEVICE_WAS_NOT_REGISTERED = 7,
            REMIXAPI_ERROR_CODE_INCOMPATIBLE_VERSION = 8,
            REMIXAPI_ERROR_CODE_SET_DLL_DIRECTORY_FAILURE = 9,
            REMIXAPI_ERROR_CODE_GET_FULL_PATH_NAME_FAILURE = 10,
            REMIXAPI_ERROR_CODE_NOT_INITIALIZED = 11,
            REMIXAPI_ERROR_CODE_FEATURE_UNAVAILABLE = 12,
            REMIXAPI_ERROR_CODE_WRONG_THREAD = 13,
            REMIXAPI_ERROR_CODE_HRESULT_NO_REQUIRED_GPU_FEATURES = unchecked((int)0x88960001),
            REMIXAPI_ERROR_CODE_HRESULT_DRIVER_VERSION_BELOW_MINIMUM = unchecked((int)0x88960002),
            REMIXAPI_ERROR_CODE_HRESULT_DXVK_INSTANCE_EXTENSION_FAIL = unchecked((int)0x88960003),
            REMIXAPI_ERROR_CODE_HRESULT_VK_CREATE_INSTANCE_FAIL = unchecked((int)0x88960004),
            REMIXAPI_ERROR_CODE_HRESULT_VK_CREATE_DEVICE_FAIL = unchecked((int)0x88960005),
            REMIXAPI_ERROR_CODE_HRESULT_GRAPHICS_QUEUE_FAMILY_MISSING = unchecked((int)0x88960006),
        }

        // Struct types - values from remix_c.h
        public enum remixapi_StructType : int
        {
            REMIXAPI_STRUCT_TYPE_NONE = 0,
            REMIXAPI_STRUCT_TYPE_INITIALIZE_LIBRARY_INFO = 1,
            REMIXAPI_STRUCT_TYPE_MATERIAL_INFO = 2,
            REMIXAPI_STRUCT_TYPE_MATERIAL_INFO_PORTAL_EXT = 3,
            REMIXAPI_STRUCT_TYPE_MATERIAL_INFO_TRANSLUCENT_EXT = 4,
            REMIXAPI_STRUCT_TYPE_MATERIAL_INFO_OPAQUE_EXT = 5,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO = 6,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_DISTANT_EXT = 7,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_CYLINDER_EXT = 8,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_DISK_EXT = 9,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_RECT_EXT = 10,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_SPHERE_EXT = 11,
            REMIXAPI_STRUCT_TYPE_MESH_INFO = 12,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO = 13,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_BONE_TRANSFORMS_EXT = 14,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_BLEND_EXT = 15,
            REMIXAPI_STRUCT_TYPE_CAMERA_INFO = 16,
            REMIXAPI_STRUCT_TYPE_CAMERA_INFO_PARAMETERIZED_EXT = 17,
            REMIXAPI_STRUCT_TYPE_MATERIAL_INFO_OPAQUE_SUBSURFACE_EXT = 18,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_OBJECT_PICKING_EXT = 19,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_DOME_EXT = 20,
            REMIXAPI_STRUCT_TYPE_LIGHT_INFO_USD_EXT = 21,
            REMIXAPI_STRUCT_TYPE_STARTUP_INFO = 22,
            REMIXAPI_STRUCT_TYPE_PRESENT_INFO = 23,
            REMIXAPI_STRUCT_TYPE_DEPRECATED_LEGACY_PARTICLE_SYSTEM = 24,
            REMIXAPI_STRUCT_TYPE_TEXTURE_INFO = 25,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_PARTICLE_SYSTEM_EXT = 26,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_GPU_INSTANCING_EXT = 27,
            REMIXAPI_STRUCT_TYPE_CAMERA_MEDIUM_INFO = 28,
            REMIXAPI_STRUCT_TYPE_FOG_INFO = 29,
            REMIXAPI_STRUCT_TYPE_INSTANCE_IDENTITY_EXT = 0x7fff1002,
            REMIXAPI_STRUCT_TYPE_MESH_UPDATE_EXT = 0x7fff1008,
            REMIXAPI_STRUCT_TYPE_MESH_MOTION_EXT = 0x7fff1009,
            REMIXAPI_STRUCT_TYPE_MATERIAL_EMISSION_EXT = 0x7fff100a,
            REMIXAPI_STRUCT_TYPE_MATERIAL_PBR_REMAP_EXT = 0x7fff101a,
            REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_TEXCOORD_TRANSFORM_EXT = 0x7fff1028,
            REMIXAPI_STRUCT_TYPE_MESH_DEFORM_EXT = 0x7fff1018,
            REMIXAPI_STRUCT_TYPE_CAMERA_MEDIUM_EXT = unchecked((int)0x7fff101c),
        }

        public enum remixapi_InstanceClassEXT : uint
        {
            REMIXAPI_INSTANCE_STATIC_EXT = 0,
            REMIXAPI_INSTANCE_DYNAMIC_EXT = 1,
            REMIXAPI_INSTANCE_RASTER_ONLY_EXT = 2,
        }

        public enum remixapi_CameraType : int
        {
            REMIXAPI_CAMERA_TYPE_WORLD = 0,
            REMIXAPI_CAMERA_TYPE_SKY = 1,
            REMIXAPI_CAMERA_TYPE_VIEW_MODEL = 2,
        }

        public enum remixapi_Format : int
        {
            REMIXAPI_FORMAT_R8G8B8A8_UNORM = 37,
            REMIXAPI_FORMAT_R8G8B8A8_SRGB = 43,
            REMIXAPI_FORMAT_B8G8R8A8_UNORM = 44,
            REMIXAPI_FORMAT_B8G8R8A8_SRGB = 50,
            REMIXAPI_FORMAT_BC1_RGB_UNORM = 131,
            REMIXAPI_FORMAT_BC1_RGB_SRGB = 132,
            REMIXAPI_FORMAT_BC3_UNORM = 135,
            REMIXAPI_FORMAT_BC3_SRGB = 136,
            REMIXAPI_FORMAT_BC5_UNORM = 139,
            REMIXAPI_FORMAT_BC7_UNORM = 145,
            REMIXAPI_FORMAT_BC7_SRGB = 146,
        }

        // Bit for bit OpenRemix's remix_c.h (not stock Remix's order).
        [Flags]
        public enum remixapi_InstanceCategoryBit : uint
        {
            REMIXAPI_INSTANCE_CATEGORY_BIT_WORLD_UI = 1 << 0,
            REMIXAPI_INSTANCE_CATEGORY_BIT_WORLD_MATTE = 1 << 1,
            REMIXAPI_INSTANCE_CATEGORY_BIT_SKY = 1 << 2,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE = 1 << 3,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_LIGHTS = 1 << 4,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_ANTI_CULLING = 1 << 5,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_MOTION_BLUR = 1 << 6,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_OPACITY_MICROMAP = 1 << 7,
            REMIXAPI_INSTANCE_CATEGORY_BIT_HIDDEN = 1 << 8,
            REMIXAPI_INSTANCE_CATEGORY_BIT_PARTICLE = 1 << 9,
            REMIXAPI_INSTANCE_CATEGORY_BIT_BEAM = 1 << 10,
            REMIXAPI_INSTANCE_CATEGORY_BIT_DECAL_STATIC = 1 << 11,
            REMIXAPI_INSTANCE_CATEGORY_BIT_DECAL_DYNAMIC = 1 << 12,
            REMIXAPI_INSTANCE_CATEGORY_BIT_DECAL_SINGLE_OFFSET = 1 << 13,
            REMIXAPI_INSTANCE_CATEGORY_BIT_DECAL_NO_OFFSET = 1 << 14,
            REMIXAPI_INSTANCE_CATEGORY_BIT_ALPHA_BLEND_TO_CUTOUT = 1 << 15,
            REMIXAPI_INSTANCE_CATEGORY_BIT_TERRAIN = 1 << 16,
            REMIXAPI_INSTANCE_CATEGORY_BIT_ANIMATED_WATER = 1 << 17,
            REMIXAPI_INSTANCE_CATEGORY_BIT_THIRD_PERSON_PLAYER_MODEL = 1 << 18,
            REMIXAPI_INSTANCE_CATEGORY_BIT_THIRD_PERSON_PLAYER_BODY = 1 << 19,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_BAKED_LIGHTING = 1 << 20,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_ALPHA_CHANNEL = 1 << 21,
            REMIXAPI_INSTANCE_CATEGORY_BIT_IGNORE_TRANSPARENCY_LAYER = 1 << 22,
            REMIXAPI_INSTANCE_CATEGORY_BIT_PARTICLE_EMITTER = 1 << 23,
            REMIXAPI_INSTANCE_CATEGORY_BIT_SMOOTH_NORMALS = 1 << 24,
            REMIXAPI_INSTANCE_CATEGORY_BIT_HAIR_CARDS = 1 << 25,
            REMIXAPI_INSTANCE_CATEGORY_BIT_VIEW_MODEL = 1 << 26,
            REMIXAPI_INSTANCE_CATEGORY_BIT_LEGACY_EMISSIVE = 1 << 27,
            REMIXAPI_INSTANCE_CATEGORY_BIT_FIRST_PERSON_PLAYER_SHADOW = 1 << 28,
        }

        #endregion

        #region Structs

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_Float2D
        {
            public float x, y;

            public remixapi_Float2D(float x, float y)
            {
                this.x = x; this.y = y;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_Float3D
        {
            public float x, y, z;

            public remixapi_Float3D(float x, float y, float z)
            {
                this.x = x; this.y = y; this.z = z;
            }
        }

        // Transform is 3x4 matrix (3 rows, 4 columns) - row major
        // float matrix[3][4]
        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct remixapi_Transform
        {
            public fixed float matrix[12]; // 3x4 = 12 floats
            
            public static remixapi_Transform Identity()
            {
                var t = new remixapi_Transform();
                // Row 0: [1, 0, 0, 0]
                t.matrix[0] = 1; t.matrix[1] = 0; t.matrix[2] = 0; t.matrix[3] = 0;
                // Row 1: [0, 1, 0, 0]
                t.matrix[4] = 0; t.matrix[5] = 1; t.matrix[6] = 0; t.matrix[7] = 0;
                // Row 2: [0, 0, 1, 0]
                t.matrix[8] = 0; t.matrix[9] = 0; t.matrix[10] = 1; t.matrix[11] = 0;
                return t;
            }
            
            public static remixapi_Transform FromMatrix(
                float m00, float m01, float m02, float m03,
                float m10, float m11, float m12, float m13,
                float m20, float m21, float m22, float m23)
            {
                var t = new remixapi_Transform();
                t.matrix[0] = m00; t.matrix[1] = m01; t.matrix[2] = m02; t.matrix[3] = m03;
                t.matrix[4] = m10; t.matrix[5] = m11; t.matrix[6] = m12; t.matrix[7] = m13;
                t.matrix[8] = m20; t.matrix[9] = m21; t.matrix[10] = m22; t.matrix[11] = m23;
                return t;
            }
        }

        // Vertex struct with padding as per remix_c.h
        // position[3], normal[3], texcoord[2], color, _pad0-6 (7 padding uint32s)
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_HardcodedVertex
        {
            public float position_x, position_y, position_z;
            public float normal_x, normal_y, normal_z;
            public float texcoord_x, texcoord_y;
            public uint color;
            public uint _pad0, _pad1, _pad2, _pad3, _pad4, _pad5, _pad6;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MeshInfoSkinning
        {
            public uint bonesPerVertex;
            public IntPtr blendWeights_values;
            public uint blendWeights_count;
            public IntPtr blendIndices_values;
            public uint blendIndices_count;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MeshInfoSurfaceTriangles
        {
            public IntPtr vertices_values;  // const remixapi_HardcodedVertex*
            public ulong vertices_count;
            public IntPtr indices_values;   // const uint32_t*
            public ulong indices_count;
            public uint skinning_hasvalue;  // remixapi_Bool
            public remixapi_MeshInfoSkinning skinning_value;
            public IntPtr material;         // remixapi_MaterialHandle
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MeshInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public ulong hash;
            public IntPtr surfaces_values;  // const remixapi_MeshInfoSurfaceTriangles*
            public uint surfaces_count;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_CameraInfoParameterizedEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public remixapi_Float3D position;
            public remixapi_Float3D forward;
            public remixapi_Float3D up;
            public remixapi_Float3D right;
            public float fovYInDegrees;
            public float aspect;
            public float nearPlane;
            public float farPlane;
        }

        // CameraInfo uses 4x4 matrices: float view[4][4], float projection[4][4]
        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct remixapi_CameraInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public remixapi_CameraType type;
            public fixed float view[16];       // 4x4 matrix
            public fixed float projection[16]; // 4x4 matrix
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint categoryFlags;  // remixapi_InstanceCategoryFlags
            public IntPtr mesh;         // remixapi_MeshHandle
            public remixapi_Transform transform;
            public uint doubleSided;    // remixapi_Bool
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfoObjectPickingEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint objectPickingValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfoBoneTransformsEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public IntPtr boneTransforms_values;  // const remixapi_Transform*
            public uint boneTransforms_count;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfoBlendEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint alphaTestEnabled;
            public byte alphaTestReferenceValue;
            // 3 bytes implicit padding before uint32 alphaTestCompareOp
            public uint alphaTestCompareOp;
            public uint alphaBlendEnabled;
            public uint srcColorBlendFactor;
            public uint dstColorBlendFactor;
            public uint colorBlendOp;
            public uint textureColorArg1Source;
            public uint textureColorArg2Source;
            public uint textureColorOperation;
            public uint textureAlphaArg1Source;
            public uint textureAlphaArg2Source;
            public uint textureAlphaOperation;
            public uint tFactor;
            public uint isTextureFactorBlend;
            public uint srcAlphaBlendFactor;
            public uint dstAlphaBlendFactor;
            public uint alphaBlendOp;
            public uint writeMask;
            public uint isVertexColorBakedLighting;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceIdentityEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public ulong instanceId;
            public uint classification;
            public uint rasterVisible;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MeshInfoUpdateEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint enabled;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MeshInfoMotionEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint enabled;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MeshInfoDeformEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialInfoEmissionEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint suppressLightGeneration;
        }

        public const uint REMIXAPI_SCENE_INSTANCE_TRANSFORM_EXT = 0x1u;
        public const uint REMIXAPI_SCENE_INSTANCE_VISIBLE_EXT = 0x2u;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_SceneInstanceChangeEXT
        {
            public ulong instance;
            public uint fields;
            public uint visible;
            public remixapi_Transform transform;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_LightInfoSphereEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public remixapi_Float3D position;
            public float radius;
            public uint shaping_hasvalue;  // remixapi_Bool
            public remixapi_LightInfoLightShaping shaping_value;
            public float volumetricRadianceScale;
        }


        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_LightInfoDomeEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public remixapi_Transform transform;
            public IntPtr colorTexture; // const wchar_t* path to DDS
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_LightInfoDistantEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public remixapi_Float3D direction;
            public float angularDiameterDegrees;
            public float volumetricRadianceScale;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_LightInfoLightShaping
        {
            public remixapi_Float3D direction;
            public float coneAngleDegrees;
            public float coneSoftness;
            public float focusExponent;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_LightInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public ulong hash;
            public remixapi_Float3D radiance;
            public uint isDynamic;       // remixapi_Bool
            public uint ignoreViewModel; // remixapi_Bool
            public uint ignoreFirstPersonPlayerShadow; // remixapi_Bool
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_StartupInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public IntPtr hwnd;
            public uint disableSrgbConversionForOutput; // remixapi_Bool
            public uint forceNoVkSwapchain;             // remixapi_Bool
            public uint editorModeEnabled;              // remixapi_Bool
            public uint combineGuiInFinalColor;         // remixapi_Bool
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_PresentInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public IntPtr hwndOverride; // Can be NULL
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_TextureInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public ulong hash;
            public uint width;
            public uint height;
            public uint depth;
            public uint mipLevels;
            public remixapi_Format format;
            public IntPtr data;     // const void*
            public ulong dataSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InitializeLibraryInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public ulong version;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_FogInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public uint mode;
            public remixapi_Float3D color;
            public float scale;
            public float end;
            public float density;
        }

        // Material structures
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct remixapi_MaterialInfo
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            public ulong hash;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string albedoTexture;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string normalTexture;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string tangentTexture;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string emissiveTexture;
            public float emissiveIntensity;
            public remixapi_Float3D emissiveColorConstant;
            public byte spriteSheetRow;
            public byte spriteSheetCol;
            public byte spriteSheetFps;
            public byte filterMode;
            public byte wrapModeU;
            public byte wrapModeV;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct remixapi_MaterialInfoOpaqueEXT
        {
            public remixapi_StructType sType;
            public IntPtr pNext;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string roughnessTexture;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string metallicTexture;
            public float anisotropy;
            public remixapi_Float3D albedoConstant;
            public float opacityConstant;
            public float roughnessConstant;
            public float metallicConstant;
            public remixapi_Bool thinFilmThickness_hasvalue;
            public float thinFilmThickness_value;
            public remixapi_Bool alphaIsThinFilmThickness;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string heightTexture;
            public float displaceIn;
            public remixapi_Bool useDrawCallAlphaState;
            public remixapi_Bool blendType_hasvalue;
            public int blendType_value;
            public remixapi_Bool invertedBlend;
            public int alphaTestType;
            public byte alphaReferenceValue;
            public float displaceOut;
        }

        /// <summary>
        /// How a roughness or metallic map's texels become values (remix_native_ext.h):
        /// x = texel[channel]; inverted, x = 1 - x; x = x^exponent; curve 0: bias + scale * x.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialPbrChannelEXT
        {
            public uint channel;   // 0 red, 1 green, 2 blue, 3 alpha
            public uint invert;    // remixapi_Bool
            public uint curve;     // 0 linear, 1 Blinn-Phong exponent
            public float exponent; // 0 to 15
            public float bias;
            public float scale;
        }

        /// <summary>
        /// Optional InstanceInfo pNext: the instance's UVs become uv * scale + offset + velocity * t
        /// (t the runtime's clock), so a scrolling texture moves without new vertices.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfoTexcoordTransformEXT
        {
            public int sType;      // REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_TEXCOORD_TRANSFORM_EXT
            public IntPtr pNext;
            public float scaleX, scaleY, offsetX, offsetY, velocityX, velocityY;
        }

        /// <summary>
        /// pNext on opaque MaterialInfo (OpenRemix remix_native_ext.h): the effects of what a screen or a
        /// portal over an opaque surface shows, as a game's screen shader applies them: tint (each channel
        /// 0..1), saturation (mix(mean, c, s); 1 none), contrast (mix(c, c*c, k); 0 none), and
        /// chromaticAberration (red right and blue left of green, a fraction of the output's width, at most 1/240).
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_MATERIAL_VIEW_EFFECTS_EXT = 0x7fff107A;

        /// <summary>
        /// pNext on opaque MaterialInfo opening a ray portal (OpenRemix remix_native_ext.h): untinted, the
        /// camera sees the portal's view without the surface's albedo on it; other rays meet the surface
        /// as before. A runtime without it multiplies the view by the albedo.
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_MATERIAL_PORTAL_VIEW_EXT = 0x7fff1080;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialInfoPortalViewEXT
        {
            public int sType;     // REMIXAPI_STRUCT_TYPE_MATERIAL_PORTAL_VIEW_EXT
            public IntPtr pNext;
            public uint untinted; // remixapi_Bool
        }

        /// <summary>
        /// pNext on opaque MaterialInfo drawn as multiplicative paint (a decal instance blending
        /// DST_COLOR * ZERO): where it covers, the receiver takes the paint's roughness and
        /// metalness (a wet film), its colour tinted by the paint.
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_MATERIAL_PAINT_FINISH_EXT = 0x7fff1079;

        /// <summary>
        /// pNext on opaque or translucent MaterialInfo (OpenRemix remix_native_ext.h): a thin film whose
        /// interference colours the reflection. strength 0..1, filmRefractiveIndex 1..3, thickness in nm
        /// (0..2000; with thicknessTexture its red lerps thicknessMin..thicknessMax), flowAmplitude nm of
        /// animated noise on the thickness, flowScale scene units across, drifting flowSpeed per second;
        /// structural 0..1 tints diffuse reflection too.
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_MATERIAL_IRIDESCENCE_EXT = 0x7fff1020;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialIridescenceEXT
        {
            public int sType;
            public IntPtr pNext;
            public IntPtr thicknessTexture; // remixapi_Path, null: thickness
            public float strength, filmRefractiveIndex, thickness;
            public float thicknessMin, thicknessMax;
            public float flowAmplitude, flowScale, flowSpeed;
            public float structural;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialInfoPaintFinishEXT
        {
            public int sType;
            public IntPtr pNext;
            public uint enabled;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialInfoViewEffectsEXT
        {
            public int sType;
            public IntPtr pNext;
            public remixapi_Float3D tint;
            public float saturation;
            public float contrast;
            public float chromaticAberration;
        }

        /// <summary>
        /// pNext on MaterialInfo (alone, or after OpaqueEXT for the look where it doesn't open):
        /// a ray portal; portal i's partner is i ^ 1. 24 bytes on x64.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialInfoPortalEXT
        {
            public int sType;      // REMIXAPI_STRUCT_TYPE_MATERIAL_INFO_PORTAL_EXT
            public IntPtr pNext;
            public byte rayPortalIndex;
            public float rotationSpeed;
        }

        /// <summary>
        /// pNext on InstanceInfo (OpenRemix remix_native_ext.h): only camera rays meet the instance
        /// (and theirs through portals); shadow, light, bounce and reflection rays pass it.
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_CAMERA_ONLY_EXT = 0x7fff1077;

        /// <summary>Optional sphere light pNext: its path-traced reach (fades to nothing at it).</summary>
        public const int REMIXAPI_STRUCT_TYPE_LIGHT_INFO_RANGE_EXT = 0x7fff107B;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_LightInfoRangeEXT
        {
            public int sType;
            public IntPtr pNext;
            public float range;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfoCameraOnlyEXT
        {
            public int sType;
            public IntPtr pNext;
        }

        /// <summary>
        /// pNext on a blended raster-only instance's InstanceInfo: what a host's particle shader does
        /// beyond texture x vertex colour (remix_native_ext.h remixapi_InstanceInfoSpriteEXT).
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_INSTANCE_INFO_SPRITE_EXT = 0x7fff1015;
        /// <summary>The sprite scatters the light where it is (the path tracer's volume cells): as
        /// dark or bright as the scene around it.</summary>
        public const uint REMIXAPI_SPRITE_LIT_EXT = 0x200;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_InstanceInfoSpriteEXT
        {
            public int sType;
            public IntPtr pNext;
            public uint flags;
            public float softDistance;
            public float softFadeStart;
            public float softFadeEnd;
        }

        /// <summary>A light shaft drawn as glowing air (remixapi_DrawVolumeShaftsEXT).</summary>
        public const int REMIXAPI_STRUCT_TYPE_VOLUME_SHAFT_EXT = 0x7fff107C;
        public const uint REMIXAPI_VOLUME_SHAFT_BOX_EXT = 0;
        public const uint REMIXAPI_VOLUME_SHAFT_ELLIPSE_EXT = 1;
        /// <summary>What stands in the shaft shadows it, down its length from its near cap.</summary>
        public const uint REMIXAPI_VOLUME_SHAFT_SHADOWED_EXT = 1;
        /// <summary>Glows at its sides, fading inward to nothing over softness of its half width.</summary>
        public const uint REMIXAPI_VOLUME_SHAFT_HOLLOW_EXT = 2;

        /// <summary>
        /// A tapered box (or the cone inscribed in it) from a near cap at origin (half extents halfU,
        /// halfV across the axis) to a far cap at origin + axis, scaled by farScale. It glows radiance
        /// per world unit seen through it at the near cap, fading to farFade times that at the far one;
        /// softness is the part of its half width over which it fades at the sides. Remix space.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_VolumeShaftEXT
        {
            public int sType;
            public IntPtr pNext;
            public remixapi_Float3D origin;
            public remixapi_Float3D axis;
            public remixapi_Float3D halfU, halfV;
            public float farScaleU, farScaleV;
            public remixapi_Float3D radiance;
            public float farFade;
            public float softness;
            public uint shape;
            public uint flags; // REMIXAPI_VOLUME_SHAFT_SHADOWED_EXT, _HOLLOW_EXT
        }

        /// <summary>
        /// Optional pNext on remixapi_VolumeShaftEXT: the planes its ends are cut by, between caps
        /// that reach past them. An OpenRemix that does not know it draws the shaft from cap to cap.
        /// </summary>
        public const int REMIXAPI_STRUCT_TYPE_VOLUME_SHAFT_ENDS_EXT = 0x7fff1080;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_VolumeShaftEndsEXT
        {
            public int sType;
            public IntPtr pNext;
            public remixapi_Float3D nearPoint, nearNormal;
            public remixapi_Float3D farPoint, farNormal;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DrawVolumeShaftsEXT(IntPtr shafts, uint count);

        /// <summary>Optional pNext on opaque MaterialInfo: remaps its roughness and metallic maps.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialPbrRemapEXT
        {
            public int sType;      // REMIXAPI_STRUCT_TYPE_MATERIAL_PBR_REMAP_EXT
            public IntPtr pNext;
            public remixapi_MaterialPbrChannelEXT roughness;
            public remixapi_MaterialPbrChannelEXT metallic;
        }

        /// <summary>
        /// Blittable version of OpaqueEXT for direct unsafe pNext chaining.
        /// Uses IntPtr instead of LPWStr strings to avoid Mono StructureToPtr issues.
        /// Layout must match remixapi_MaterialInfoOpaqueEXT exactly (112 bytes on x64).
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_MaterialInfoOpaqueEXT_Raw
        {
            public int sType;            // remixapi_StructType
            public IntPtr pNext;
            public IntPtr roughnessTexture; // null = no texture
            public IntPtr metallicTexture;  // null = no texture
            public float anisotropy;
            public float albedoConstant_x;
            public float albedoConstant_y;
            public float albedoConstant_z;
            public float opacityConstant;
            public float roughnessConstant;
            public float metallicConstant;
            public int thinFilmThickness_hasvalue; // remixapi_Bool (uint32)
            public float thinFilmThickness_value;
            public int alphaIsThinFilmThickness;   // remixapi_Bool (uint32)
            public IntPtr heightTexture;   // null = no texture
            public float displaceIn;
            public int useDrawCallAlphaState;       // remixapi_Bool (uint32)
            public int blendType_hasvalue;          // remixapi_Bool (uint32)
            public int blendType_value;
            public int invertedBlend;               // remixapi_Bool (uint32)
            public int alphaTestType;
            public byte alphaReferenceValue;
            // 3 bytes implicit padding (C# Sequential matches C struct packing)
            public float displaceOut;
        }

        /// <summary>
        /// Layout matches remixapi_MaterialInfoTranslucentEXT exactly (56 bytes on x64).
        /// Used for path-traced translucent materials in OpenRemix (Water and Glass).
        /// - Without thin wall (thinWallThickness_hasvalue=0, transmittanceMeasurementDistance>0):
        ///   Treated as a translucent liquid body (water) with Snell's law refraction, TIR, and Beer-Lambert volumetric absorption.
        /// - With thin wall (thinWallThickness_hasvalue=1):
        ///   Treated as a thin transmission sheet (glass/window) with Fresnel reflection and transmission tint.
        /// </summary>
        [StructLayout(LayoutKind.Explicit, Size = 56)]
        public struct remixapi_MaterialInfoTranslucentEXT_Raw
        {
            [FieldOffset(0)] public int sType;                                 // REMIXAPI_STRUCT_TYPE_MATERIAL_INFO_TRANSLUCENT_EXT (4)
            [FieldOffset(8)] public IntPtr pNext;
            [FieldOffset(16)] public IntPtr transmittanceTexture;               // UTF-8 const char* or null
            [FieldOffset(24)] public float refractiveIndex;
            [FieldOffset(28)] public remixapi_Float3D transmittanceColor;       // 12 bytes
            [FieldOffset(40)] public float transmittanceMeasurementDistance;
            [FieldOffset(44)] public int thinWallThickness_hasvalue;            // remixapi_Bool (int32)
            [FieldOffset(48)] public float thinWallThickness_value;
            [FieldOffset(52)] public int useDiffuseLayer;                       // remixapi_Bool (int32)
        }

        /// <summary>
        /// Optional pNext on a world CameraInfo (REMIXAPI_STRUCT_TYPE_CAMERA_MEDIUM_EXT = 0x7fff101c, 40 bytes on x64).
        /// Notifies OpenRemix when the camera is submerged inside a translucent body (underwater).
        /// When inside=1, primary rays undergo volumetric absorption and looking up at the water surface renders Snell's window.
        /// </summary>
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        public struct remixapi_CameraMediumEXT
        {
            [FieldOffset(0)] public int sType;                                 // 0x7fff101c
            [FieldOffset(8)] public IntPtr pNext;
            [FieldOffset(16)] public int inside;                                // remixapi_Bool: 1=underwater, 0=air
            [FieldOffset(20)] public remixapi_Float3D transmittanceColor;       // 12 bytes
            [FieldOffset(32)] public float transmittanceMeasurementDistance;
        }

        /// <summary>
        /// OpenRemix CPU wall times for the last Present attempt (176 bytes on x64).
        /// Geometry, allocation, upload and acceleration times are nested within recordMilliseconds.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_FramePerformanceEXT
        {
            public uint structSize;
            public uint presented;
            public ulong attempts;
            public ulong presentations;
            public double presentMilliseconds;
            public double sceneMilliseconds;
            public double recordMilliseconds;
            public double geometryMilliseconds;
            public double allocationMilliseconds;
            public double uploadMilliseconds;
            public double accelerationMilliseconds;
            public double fenceMilliseconds;
            public double acquireMilliseconds;
            public double submitMilliseconds;
            public double queuePresentMilliseconds;
            public ulong geometryConversions;
            public ulong geometryCacheHits;
            public ulong uploadBytes;
            public ulong bufferAllocations;
            public ulong allocationBytes;
            public ulong bufferCacheHits;
            public ulong memoryAllocations;
            public ulong memoryAllocationBytes;
        }

        /// <summary>
        /// OpenRemix CPU wall-time breakdown of the last Present attempt's command recording (264 bytes on x64).
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_FrameBreakdownEXT
        {
            public uint structSize;
            public uint reserved;
            public double rasterPrepareMilliseconds;
            public double rasterSkinningMilliseconds;
            public double traceBeginMilliseconds;
            public double traceSetupMilliseconds;
            public double traceSurfacesMilliseconds;
            public double materialMilliseconds;
            public double temporalMilliseconds;
            public double retireMilliseconds;
            public double traceAccelerationMilliseconds;
            public double tableMilliseconds;
            public double lightingMilliseconds;
            public double sharcMilliseconds;
            public double signatureMilliseconds;
            public double descriptorMilliseconds;
            public double primaryMilliseconds;
            public double passesMilliseconds;
            public double postMilliseconds;
            public double compositeMilliseconds;
            public double uiMilliseconds;
            public double snapshotMilliseconds;
            public double otherMilliseconds;
            public double presentSetupMilliseconds;
            public double presentReleaseMilliseconds;
            public ulong traceInstances;
            public ulong traceSurfaces;
            public ulong primaryDraws;
            public ulong rasterDraws;
            public ulong textureDescriptors;
            public ulong rasterSkinnedVertices;
            public ulong rasterUploadBytes;
            public ulong rasterCulledDraws;
        }

        /// <summary>
        /// OpenRemix CPU breakdown of the last traced frame's scene preparation by step (168 bytes on x64).
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_ScenePreparationEXT
        {
            public uint structSize;
            public uint staticActive;
            public double totalMilliseconds;
            public double frameMilliseconds;
            public double pruneMilliseconds;
            public double stageMilliseconds;
            public double gatherMilliseconds;
            public double splitMilliseconds;
            public double treeMilliseconds;
            public double visibilityMilliseconds;
            public double staticSyncMilliseconds;
            public double staticTableMilliseconds;
            public ulong staticUnits;
            public ulong staticChanges;
            public ulong staticRebuiltUnits;
            public ulong staticRemovedUnits;
            public ulong staticResyncs;
            public ulong staticReusedSurfaces;
            public ulong staticRebuiltSurfaces;
            public ulong frameInstances;
            public ulong lights;
            public ulong sphereLights;
        }

        /// <summary>
        /// OpenRemix GPU tracing and BVH build statistics (128 bytes on x64).
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_TracingStatisticsEXT
        {
            public uint structSize;
            public uint samplesPerPixel;
            public uint indirectBounces;
            public uint accumulationEnabled;
            public ulong accumulationCount;
            public ulong sampleSequence;
            public ulong sceneGeneration;
            public ulong blasBuilds;
            public ulong blasRefits;
            public ulong blasCompactions;
            public ulong staticTlasBuilds;
            public ulong dynamicTlasBuilds;
            public ulong dynamicTlasRefits;
            public ulong accelerationBytes;
            public ulong peakAccelerationBytes;
            public uint dynamicRebuildReason;
            public uint dynamicRefitCount;
            public float gpuBuildMilliseconds;
            public float gpuTraceMilliseconds;
            public uint gpuTimingsAvailable;
            public uint redrawRequested;
        }

        /// <summary>
        /// OpenRemix cumulative texture and material turnover statistics (168 bytes on x64).
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_TextureStatisticsEXT
        {
            public uint structSize;
            public uint reserved;
            public ulong texturesCreated;
            public ulong texturesDestroyed;
            public ulong materialsCreated;
            public ulong materialsDestroyed;
            public ulong updateCalls;
            public ulong updates;
            public ulong updateBytes;
            public double updateMilliseconds;
            public ulong uploads;
            public ulong uploadBytes;
            public double uploadMilliseconds;
            public ulong gpuTexturesCreated;
            public ulong gpuTexturesDestroyed;
            public ulong gpuMaterialsCreated;
            public ulong gpuMaterialsDestroyed;
            public ulong gpuCreateBytes;
            public double gpuCreateMilliseconds;
            public double gpuDestroyMilliseconds;
            public ulong emissionRefreshes;
            public double emissionRefreshMilliseconds;
        }

        #endregion

        #region Function Pointer Delegates

        // All Remix API functions use __stdcall convention
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_Shutdown();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_CreateMaterial(
            ref remixapi_MaterialInfo info, out IntPtr out_handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DestroyMaterial(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_CreateMesh(
            ref remixapi_MeshInfo info, out IntPtr out_handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DestroyMesh(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_SetupCamera(ref remixapi_CameraInfo info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DrawInstance(ref remixapi_InstanceInfo info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_CreateLight(
            ref remixapi_LightInfo info, out IntPtr out_handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DestroyLight(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DrawLightInstance(IntPtr lightHandle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_SetConfigVariable(
            [MarshalAs(UnmanagedType.LPStr)] string key,
            [MarshalAs(UnmanagedType.LPStr)] string value);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_AddTextureHash(
            [MarshalAs(UnmanagedType.LPStr)] string textureCategory,
            [MarshalAs(UnmanagedType.LPStr)] string textureHash);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_RemoveTextureHash(
            [MarshalAs(UnmanagedType.LPStr)] string textureCategory,
            [MarshalAs(UnmanagedType.LPStr)] string textureHash);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_Startup(ref remixapi_StartupInfo info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_Present(ref remixapi_PresentInfo info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_InitializeLibrary(
            ref remixapi_InitializeLibraryInfo info,
            IntPtr out_result);

        // DXVK interop functions
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_dxvk_CreateD3D9(
            uint editorModeEnabled,  // remixapi_Bool
            out IntPtr out_pD3D9);   // IDirect3D9Ex**

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_dxvk_RegisterD3D9Device(
            IntPtr d3d9Device);      // IDirect3DDevice9Ex*

        // Texture functions
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_CreateTexture(
            ref remixapi_TextureInfo info, out IntPtr out_handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DestroyTexture(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DrawScreenOverlay(
            IntPtr pixels,
            uint width,
            uint height,
            remixapi_Format format,
            float opacity);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_SetFogState(ref remixapi_FogInfo info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetFramePerformanceEXT(ref remixapi_FramePerformanceEXT statistics);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetFrameBreakdownEXT(ref remixapi_FrameBreakdownEXT statistics);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetScenePreparationEXT(ref remixapi_ScenePreparationEXT statistics);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetTracingStatisticsEXT(ref remixapi_TracingStatisticsEXT statistics);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetTextureStatisticsEXT(ref remixapi_TextureStatisticsEXT statistics);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_AddSceneInstancesEXT(IntPtr infos, uint count, IntPtr outInstances);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_ChangeSceneInstancesEXT(IntPtr changes, uint count);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_RemoveSceneInstancesEXT(IntPtr instances, uint count);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_DrawSceneInstancesEXT(IntPtr origin);

        // remix_bake_ext.h: the static scene Forward+ bakes its lightmaps and probes from.
        public const uint REMIXAPI_BAKE_SCENE_VERSION_EXT = 1;
        public const uint REMIXAPI_BAKE_SCENE_LOADING_EXT = 0;
        public const uint REMIXAPI_BAKE_SCENE_READY_EXT = 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_BakeSceneInfoEXT
        {
            public uint structSize, version;
            public ulong sceneId, revision; // nonzero map identity, host input revision
            public float sceneScale;        // metres per world unit
            public uint state;
            public uint instanceCount, lightCount;
            public IntPtr instances;        // const uint64_t* (AddSceneInstancesEXT handles)
            public IntPtr lights;           // const remixapi_LightHandle*
        }

        public const uint REMIXAPI_BAKE_WAITING_EXT = 0, REMIXAPI_BAKE_PREPARING_EXT = 1, REMIXAPI_BAKE_TRACING_EXT = 2,
            REMIXAPI_BAKE_READY_EXT = 3, REMIXAPI_BAKE_FAILED_EXT = 4, REMIXAPI_BAKE_UNSUPPORTED_EXT = 5, REMIXAPI_BAKE_DISABLED_EXT = 6;

        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct remixapi_BakeStatisticsEXT
        {
            public uint structSize, state, supported, active;
            public ulong requestedScene, requestedHash, activeHash;
            public uint probes, completed, samples, bounces;
            public ulong memoryBytes;
            public fixed byte status[192];
            public uint reflectionRequested, reflectionPending, reflectionActive, reflectionFailed;
        }

        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct remixapi_BackendCapabilitiesEXT
        {
            public uint structSize, supportedBackends, activeBackend, requestedBackend;
            public fixed byte unavailableReason[256];
        }
        public const uint REMIXAPI_BACKEND_FORWARD_PLUS = 2;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_SetBakeSceneEXT(IntPtr info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetBakeStatisticsEXT(ref remixapi_BakeStatisticsEXT statistics);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_GetBackendCapabilitiesEXT(ref remixapi_BackendCapabilitiesEXT capabilities);

        #endregion

        #region Interface Struct

        // This struct layout MUST match remix_c.h exactly!
        // Order matters - it's the order in which function pointers appear
        [StructLayout(LayoutKind.Sequential)]
        public struct remixapi_Interface
        {
            public IntPtr Shutdown;              // PFN_remixapi_Shutdown
            public IntPtr CreateMaterial;        // PFN_remixapi_CreateMaterial
            public IntPtr DestroyMaterial;       // PFN_remixapi_DestroyMaterial
            public IntPtr CreateMesh;            // PFN_remixapi_CreateMesh
            public IntPtr CreateMeshBatched;     // PFN_remixapi_CreateMeshBatched
            public IntPtr DestroyMesh;           // PFN_remixapi_DestroyMesh
            public IntPtr SetupCamera;           // PFN_remixapi_SetupCamera
            public IntPtr DrawInstance;          // PFN_remixapi_DrawInstance
            public IntPtr CreateLight;           // PFN_remixapi_CreateLight
            public IntPtr CreateLightBatched;    // PFN_remixapi_CreateLightBatched
            public IntPtr DestroyLight;          // PFN_remixapi_DestroyLight
            public IntPtr DrawLightInstance;     // PFN_remixapi_DrawLightInstance
            public IntPtr SetConfigVariable;     // PFN_remixapi_SetConfigVariable
            public IntPtr AddTextureHash;        // PFN_remixapi_AddTextureHash
            public IntPtr RemoveTextureHash;     // PFN_remixapi_RemoveTextureHash
            public IntPtr CreateTexture;         // PFN_remixapi_CreateTexture
            public IntPtr DestroyTexture;        // PFN_remixapi_DestroyTexture
            // DXVK interoperability
            public IntPtr dxvk_CreateD3D9;       // PFN_remixapi_dxvk_CreateD3D9
            public IntPtr dxvk_RegisterD3D9Device;
            public IntPtr dxvk_GetExternalSwapchain;
            public IntPtr dxvk_GetVkImage;
            public IntPtr dxvk_CopyRenderingOutput;
            public IntPtr dxvk_SetDefaultOutput;
            public IntPtr dxvk_GetTextureHash;
            public IntPtr dxvk_GetSharedD3D11TextureHandle;
            // Object picking utils
            public IntPtr pick_RequestObjectPicking;
            public IntPtr pick_HighlightObjects;
            // Core functions
            public IntPtr Startup;               // PFN_remixapi_Startup
            public IntPtr Present;               // PFN_remixapi_Present
            public IntPtr GetUIState;
            public IntPtr SetUIState;
            // Optional extension functions (v0.5.1+)
            public IntPtr RegisterCallbacks;
            public IntPtr AutoInstancePersistentLights;
            public IntPtr UpdateLightDefinition;
            public IntPtr DrawScreenOverlay;
            public IntPtr SetGameValue;
            public IntPtr RequestVramCompaction;
            public IntPtr GetVramStats;
            public IntPtr RequestTextureVramFree;
            public IntPtr GetGameValue;
            public IntPtr SetFogState;
            public IntPtr SetScreenTint;
            public IntPtr RegisterUITexture;
            public IntPtr FreeUITexture;
            public IntPtr SubmitUIDrawList;
            public IntPtr RequestPresentedScreenshot;
            public IntPtr SetCameraMediumMaterial;
            // Native window, input, and runtime capability API (v0.1001+)
            public IntPtr PumpEvents;
            public IntPtr GetWindowState;
            public IntPtr PollMouseState;
            public IntPtr IsKeyDown;
            public IntPtr SetMouseGrabbed;
            public IntPtr SetCursorPosition;
            public IntPtr SetFullscreen;
            public IntPtr GetFeatureAvailability;
        }

        #endregion

        #region DLL Loading

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string lpFileName, IntPtr hFile, uint dwFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr hModule);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetDllDirectoryW(uint nBufferLength, [Out] char[] lpBuffer);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetDllDirectoryW(string lpPathName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFullPathNameW(
            string lpFileName,
            uint nBufferLength,
            [Out] char[] lpBuffer,
            IntPtr lpFilePart);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_PumpEvents();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_UIState PFN_remixapi_GetUIState();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate remixapi_ErrorCode PFN_remixapi_SetUIState(remixapi_UIState state);

        public static PFN_remixapi_GetUIState GetUIStateFunc;
        public static PFN_remixapi_SetUIState SetUIStateFunc;
        public static PFN_remixapi_DrawScreenOverlay DrawScreenOverlayFunc;
        public static PFN_remixapi_SetFogState SetFogStateFunc;
        public static PFN_remixapi_PumpEvents NativePumpEvents { get; private set; }
        public static PFN_remixapi_GetFramePerformanceEXT GetFramePerformanceEXTFunc { get; private set; }
        public static PFN_remixapi_GetFrameBreakdownEXT GetFrameBreakdownEXTFunc { get; private set; }
        public static PFN_remixapi_GetScenePreparationEXT GetScenePreparationEXTFunc { get; private set; }
        public static PFN_remixapi_GetTracingStatisticsEXT GetTracingStatisticsEXTFunc { get; private set; }
        public static PFN_remixapi_GetTextureStatisticsEXT GetTextureStatisticsEXTFunc { get; private set; }
        public static PFN_remixapi_AddSceneInstancesEXT AddSceneInstancesEXTFunc { get; private set; }
        /// <summary>Null on a remix.dll without light shafts.</summary>
        public static PFN_remixapi_DrawVolumeShaftsEXT DrawVolumeShaftsEXTFunc { get; private set; }
        /// <summary>The runtime knows REMIXAPI_SPRITE_LIT_EXT (remixapi_SpriteLitSupportedEXT exported).</summary>
        public static bool SpriteLitSupported { get; private set; }
        public static PFN_remixapi_ChangeSceneInstancesEXT ChangeSceneInstancesEXTFunc { get; private set; }
        public static PFN_remixapi_RemoveSceneInstancesEXT RemoveSceneInstancesEXTFunc { get; private set; }
        public static PFN_remixapi_DrawSceneInstancesEXT DrawSceneInstancesEXTFunc { get; private set; }
        public static PFN_remixapi_SetBakeSceneEXT SetBakeSceneEXTFunc { get; private set; }
        public static PFN_remixapi_GetBakeStatisticsEXT GetBakeStatisticsEXTFunc { get; private set; }
        public static PFN_remixapi_GetBackendCapabilitiesEXT GetBackendCapabilitiesEXTFunc { get; private set; }

        public static bool HasRetainedSceneInstancesEXT => 
            AddSceneInstancesEXTFunc != null && 
            ChangeSceneInstancesEXTFunc != null && 
            RemoveSceneInstancesEXTFunc != null && 
            DrawSceneInstancesEXTFunc != null;

        private static IntPtr _remixDll = IntPtr.Zero;

        public static string LoadedApiVersion { get; private set; }

        /// <summary>Handle to the loaded remix.dll. Used by RemixImGui for GetProcAddress.</summary>
        public static IntPtr RemixDllHandle => _remixDll;

        /// <summary>Resolve a native export from the Remix DLL by name.</summary>
        public static IntPtr GetRemixProcAddress(string name) => GetProcAddress(_remixDll, name);

        /// <summary>
        /// Load Remix DLL and initialize the API interface.
        /// This mirrors remixapi_lib_loadRemixDllAndInitialize from remix_c.h
        /// </summary>
        public static remixapi_ErrorCode InitializeRemixAPI(string dllPath, out remixapi_Interface remixInterface, out IntPtr remixDll)
        {
            remixInterface = new remixapi_Interface();
            remixDll = IntPtr.Zero;

            if (string.IsNullOrEmpty(dllPath))
            {
                return remixapi_ErrorCode.REMIXAPI_ERROR_CODE_INVALID_ARGUMENTS;
            }

            IntPtr hModule = LoadRemixLibrary(dllPath);
            if (hModule == IntPtr.Zero)
            {
                return remixapi_ErrorCode.REMIXAPI_ERROR_CODE_LOAD_LIBRARY_FAILURE;
            }

            // Get the initialization function
            IntPtr initFuncPtr = GetProcAddress(hModule, "remixapi_InitializeLibrary");
            if (initFuncPtr == IntPtr.Zero)
            {
                FreeLibrary(hModule);
                return remixapi_ErrorCode.REMIXAPI_ERROR_CODE_GET_PROC_ADDRESS_FAILURE;
            }

            // Convert to delegate
            var initFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_InitializeLibrary>(initFuncPtr);

            var result = InitializeRemixInterface(initFunc, out remixInterface, out string apiVersion);
            
            if (result != remixapi_ErrorCode.REMIXAPI_ERROR_CODE_SUCCESS)
            {
                FreeLibrary(hModule);
                return result;
            }

            remixDll = hModule;
            _remixDll = hModule;
            IntPtr getUIStatePtr = GetProcAddress(hModule, "remixapi_GetUIState");
            if (getUIStatePtr != IntPtr.Zero)
            {
                GetUIStateFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetUIState>(getUIStatePtr);
            }
            IntPtr setUIStatePtr = GetProcAddress(hModule, "remixapi_SetUIState");
            if (setUIStatePtr != IntPtr.Zero)
            {
                SetUIStateFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_SetUIState>(setUIStatePtr);
            }
            if (remixInterface.DrawScreenOverlay != IntPtr.Zero)
            {
                DrawScreenOverlayFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_DrawScreenOverlay>(remixInterface.DrawScreenOverlay);
            }
            IntPtr setFogStatePtr = remixInterface.SetFogState;
            if (setFogStatePtr == IntPtr.Zero)
            {
                setFogStatePtr = GetProcAddress(hModule, "remixapi_SetFogState");
            }
            if (setFogStatePtr != IntPtr.Zero)
            {
                SetFogStateFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_SetFogState>(setFogStatePtr);
            }

            LoadedApiVersion = apiVersion;
            NativeLogForwarder.Install();
            IntPtr pumpPtr = GetProcAddress(hModule, "remixapi_PumpEvents");
            if (pumpPtr != IntPtr.Zero)
                NativePumpEvents = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_PumpEvents>(pumpPtr);

            IntPtr perfPtr = GetProcAddress(hModule, "remixapi_GetFramePerformanceEXT");
            if (perfPtr != IntPtr.Zero)
                GetFramePerformanceEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetFramePerformanceEXT>(perfPtr);

            IntPtr breakdownPtr = GetProcAddress(hModule, "remixapi_GetFrameBreakdownEXT");
            if (breakdownPtr != IntPtr.Zero)
                GetFrameBreakdownEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetFrameBreakdownEXT>(breakdownPtr);

            IntPtr scenePrepPtr = GetProcAddress(hModule, "remixapi_GetScenePreparationEXT");
            if (scenePrepPtr != IntPtr.Zero)
                GetScenePreparationEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetScenePreparationEXT>(scenePrepPtr);

            IntPtr tracingPtr = GetProcAddress(hModule, "remixapi_GetTracingStatisticsEXT");
            if (tracingPtr != IntPtr.Zero)
                GetTracingStatisticsEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetTracingStatisticsEXT>(tracingPtr);

            IntPtr texStatsPtr = GetProcAddress(hModule, "remixapi_GetTextureStatisticsEXT");
            if (texStatsPtr != IntPtr.Zero)
                GetTextureStatisticsEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetTextureStatisticsEXT>(texStatsPtr);

            IntPtr addSceneInstPtr = GetProcAddress(hModule, "remixapi_AddSceneInstancesEXT");
            if (addSceneInstPtr != IntPtr.Zero)
                AddSceneInstancesEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_AddSceneInstancesEXT>(addSceneInstPtr);

            // A runtime without lit sprites refuses the flag (the instance is not drawn): asked first.
            SpriteLitSupported = GetProcAddress(hModule, "remixapi_SpriteLitSupportedEXT") != IntPtr.Zero;

            IntPtr shaftsPtr = GetProcAddress(hModule, "remixapi_DrawVolumeShaftsEXT");
            if (shaftsPtr != IntPtr.Zero)
                DrawVolumeShaftsEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_DrawVolumeShaftsEXT>(shaftsPtr);

            IntPtr changeSceneInstPtr = GetProcAddress(hModule, "remixapi_ChangeSceneInstancesEXT");
            if (changeSceneInstPtr != IntPtr.Zero)
                ChangeSceneInstancesEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_ChangeSceneInstancesEXT>(changeSceneInstPtr);

            IntPtr removeSceneInstPtr = GetProcAddress(hModule, "remixapi_RemoveSceneInstancesEXT");
            if (removeSceneInstPtr != IntPtr.Zero)
                RemoveSceneInstancesEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_RemoveSceneInstancesEXT>(removeSceneInstPtr);

            IntPtr setBakeScenePtr = GetProcAddress(hModule, "remixapi_SetBakeSceneEXT");
            if (setBakeScenePtr != IntPtr.Zero)
                SetBakeSceneEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_SetBakeSceneEXT>(setBakeScenePtr);
            IntPtr bakeStatsPtr = GetProcAddress(hModule, "remixapi_GetBakeStatisticsEXT");
            if (bakeStatsPtr != IntPtr.Zero)
                GetBakeStatisticsEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetBakeStatisticsEXT>(bakeStatsPtr);
            IntPtr backendCapsPtr = GetProcAddress(hModule, "remixapi_GetBackendCapabilitiesEXT");
            if (backendCapsPtr != IntPtr.Zero)
                GetBackendCapabilitiesEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_GetBackendCapabilitiesEXT>(backendCapsPtr);

            IntPtr drawSceneInstPtr = GetProcAddress(hModule, "remixapi_DrawSceneInstancesEXT");
            if (drawSceneInstPtr != IntPtr.Zero)
                DrawSceneInstancesEXTFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_DrawSceneInstancesEXT>(drawSceneInstPtr);

            // Scene geometry is submitted only as retained instances.
            if (!HasRetainedSceneInstancesEXT)
                return remixapi_ErrorCode.REMIXAPI_ERROR_CODE_GET_PROC_ADDRESS_FAILURE;
            return remixapi_ErrorCode.REMIXAPI_ERROR_CODE_SUCCESS;
        }

        private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;

        /// <summary>
        /// Loads remix.dll from its own directory, which holds its dependencies (SDL3, USD,
        /// oneTBB): its static imports resolve there (LOAD_WITH_ALTERED_SEARCH_PATH), and the
        /// directory stays in the process's DLL search path for what remix.dll and USD's plugins
        /// load by name later.
        /// </summary>
        private static IntPtr LoadRemixLibrary(string dllPath)
        {
            string fullPath = GetAbsolutePath(dllPath);
            if (fullPath == null)
                return IntPtr.Zero;
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                SetDllDirectoryW(directory);
            IntPtr hModule = LoadLibraryExW(fullPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
            return HasInitializeLibraryExport(hModule) ? hModule : IntPtr.Zero;
        }

        private static bool HasInitializeLibraryExport(IntPtr hModule)
        {
            if (hModule == IntPtr.Zero)
            {
                return false;
            }

            if (GetProcAddress(hModule, "remixapi_InitializeLibrary") != IntPtr.Zero)
            {
                return true;
            }

            FreeLibrary(hModule);
            return false;
        }

        private static string GetAbsolutePath(string dllPath)
        {
            var buffer = new char[MAX_PATH];
            uint result = GetFullPathNameW(dllPath, (uint)buffer.Length, buffer, IntPtr.Zero);
            if (result == 0 || result >= buffer.Length)
            {
                return null;
            }

            return new string(buffer, 0, (int)result);
        }

        /// <summary>
        /// Shutdown and unload the Remix DLL.
        /// This mirrors remixapi_lib_shutdownAndUnloadRemixDll from remix_c.h
        /// </summary>
        public static remixapi_ErrorCode ShutdownAndUnloadRemixDll(ref remixapi_Interface remixInterface, IntPtr remixDll)
        {
            if (remixInterface.Shutdown == IntPtr.Zero)
            {
                if (remixDll != IntPtr.Zero)
                {
                    FreeLibrary(remixDll);
                }
                return remixapi_ErrorCode.REMIXAPI_ERROR_CODE_INVALID_ARGUMENTS;
            }

            var shutdownFunc = Marshal.GetDelegateForFunctionPointer<PFN_remixapi_Shutdown>(remixInterface.Shutdown);
            var status = shutdownFunc();

            if (remixDll != IntPtr.Zero)
            {
                FreeLibrary(remixDll);
            }

            remixInterface = new remixapi_Interface();
            _remixDll = IntPtr.Zero;
            LoadedApiVersion = null;
            NativePumpEvents = null;
            GetFramePerformanceEXTFunc = null;
            GetFrameBreakdownEXTFunc = null;
            GetScenePreparationEXTFunc = null;
            GetTracingStatisticsEXTFunc = null;
            GetTextureStatisticsEXTFunc = null;
            AddSceneInstancesEXTFunc = null;
            ChangeSceneInstancesEXTFunc = null;
            RemoveSceneInstancesEXTFunc = null;
            DrawSceneInstancesEXTFunc = null;
            SetBakeSceneEXTFunc = null;
            GetBakeStatisticsEXTFunc = null;
            GetBackendCapabilitiesEXTFunc = null;
            SetFogStateFunc = null;
            GetUIStateFunc = null;
            SetUIStateFunc = null;
            DrawScreenOverlayFunc = null;
            return status;
        }

        #endregion

        #region Helper Methods

        private static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        /// <summary>
        /// Create a vertex with position, normal, texcoord and color
        /// </summary>
        public static remixapi_HardcodedVertex MakeVertex(float x, float y, float z, 
            float nx = 0, float ny = 0, float nz = -1,
            float u = 0, float v = 0, uint color = 0xFFFFFFFF)
        {
            return new remixapi_HardcodedVertex
            {
                position_x = IsFinite(x) ? x : 0f,
                position_y = IsFinite(y) ? y : 0f,
                position_z = IsFinite(z) ? z : 0f,
                normal_x = IsFinite(nx) ? nx : 0f,
                normal_y = IsFinite(ny) ? ny : 0f,
                normal_z = IsFinite(nz) ? nz : -1f,
                texcoord_x = IsFinite(u) ? u : 0f,
                texcoord_y = IsFinite(v) ? v : 0f,
                color = color,
                _pad0 = 0, _pad1 = 0, _pad2 = 0, _pad3 = 0, _pad4 = 0, _pad5 = 0, _pad6 = 0
            };
        }

        #endregion
    }
}
