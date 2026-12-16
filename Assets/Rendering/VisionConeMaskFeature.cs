using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

public class VisionConeMaskFeature : ScriptableRendererFeature {
    public Color shadowColor = Color.black;

    static readonly int globalShadowColorID = Shader.PropertyToID("_GlobalShadowColor");
    Material maskMaterial;
    VisionMaskPass maskPass;

    public override void Create() {
        Shader shader = Shader.Find("Hidden/2D/VisionConeScreenMask");
        if (shader != null)
            maskMaterial = CoreUtils.CreateEngineMaterial(shader);

        maskPass = new VisionMaskPass {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) {
        if (maskMaterial == null || renderingData.cameraData.isPreviewCamera)
            return;

        Shader.SetGlobalColor(globalShadowColorID, shadowColor);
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
