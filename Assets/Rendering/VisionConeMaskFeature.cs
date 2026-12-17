using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

public class VisionConeMaskFeature : ScriptableRendererFeature {
    [Tooltip("What unseen areas look like. Keep alpha at 1: it has to hide everything")]
    public Color shadowColor = Color.black;
    [Tooltip("Hidden/2D/VisionConeScreenMask. Must be assigned here, or builds strip the shader")]
    [SerializeField] Shader maskShader;

    // A biome's own darkness (CaveBiome). Static, so the renderer asset is never changed while playing
    public static Color? ShadowOverride;

    static readonly int globalShadowColorID = Shader.PropertyToID("_GlobalShadowColor");
    static readonly int visionMaskOnID = Shader.PropertyToID("_VisionMaskOn"); // read by CaveEdge
    Material maskMaterial;
    VisionMaskPass maskPass;

    public override void Create() {
        Shader shader = maskShader != null ? maskShader : Shader.Find("Hidden/2D/VisionConeScreenMask");
        CoreUtils.Destroy(maskMaterial); // Create also runs on every Inspector change
        if (shader != null)
            maskMaterial = CoreUtils.CreateEngineMaterial(shader);

        maskPass = new VisionMaskPass {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) {
        // SpriteVisionMaskedLit reads this too, so set it even when the mask is skipped
        Shader.SetGlobalColor(globalShadowColorID, (ShadowOverride ?? shadowColor).linear); // globals skip the usual gamma conversion

        bool masked = maskMaterial != null && renderingData.cameraData.cameraType == CameraType.Game && VisionConeSource.HasActive;
        Shader.SetGlobalFloat(visionMaskOnID, masked ? 1f : 0f);
        if (!masked) return;

        maskPass.Setup(maskMaterial);
        renderer.EnqueuePass(maskPass);
    }

    protected override void Dispose(bool disposing) {
        CoreUtils.Destroy(maskMaterial);
    }

    class VisionMaskPass : ScriptableRenderPass {
        Material material;

        public void Setup(Material mat) => material = mat;

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData) {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer)
                return;

            TextureHandle source = resourceData.activeColorTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(source);
            desc.name = "_VisionConeMaskTemp";
            desc.clearBuffer = false;

            TextureHandle temp = renderGraph.CreateTexture(desc);

            var blitParams = new RenderGraphUtils.BlitMaterialParameters(source, temp, material, 0);
            renderGraph.AddBlitPass(blitParams, "Vision Cone Volumetric Mask");
            renderGraph.AddCopyPass(temp, source, "Copy Masked Color");
        }
    }
}
