using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public class RadianceBuffersFeature : ScriptableRendererFeature
{
    public enum DebugView
    {
        None,
        Emission,
        Transmittance,
        SDFDistance,
        SDFDirection,
        LightMap
    }

    [System.Serializable]
    public class Settings
    {
        [Header("Compute Shaders")]
        public ComputeShader jfaCompute;
        public ComputeShader rcCompute;

        [Header("Radiance Cascades")]
        [Range(0.25f, 1f)] public float resolutionScale = 0.5f;
        [Range(4, 6)] public int numCascades = 6;
        [Range(1f, 8f)] public float baseInterval = 3.0f;
        public Color ambientColor = new Color(0.03f, 0.03f, 0.05f, 1f);

        [Header("Debug")]
        public DebugView debugView = DebugView.None;
        public float maxDebugSDFDistance = 400f;
    }

    public Settings settings = new Settings();
    private RadiancePipelinePass pipelinePass;
    private RadianceDebugPass debugPass;

    public override void Create()
    {
        pipelinePass = new RadiancePipelinePass(settings)
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents
        };

        debugPass = new RadianceDebugPass(settings)
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        CameraType camType = renderingData.cameraData.cameraType;
        if (camType != CameraType.Game && camType != CameraType.SceneView)
            return;

        if (Application.isPlaying && camType == CameraType.SceneView)
            return;

        renderer.EnqueuePass(pipelinePass);

        if (settings.debugView != DebugView.None)
        {
            renderer.EnqueuePass(debugPass);
        }
    }

    public class RadianceFrameData : ContextItem
    {
        public TextureHandle emissionTex;
        public TextureHandle transmittanceTex;
        public TextureHandle sdfTex;
        public TextureHandle lightMapTex;
        public int width;
        public int height;

        public override void Reset()
        {
            emissionTex = TextureHandle.nullHandle;
            transmittanceTex = TextureHandle.nullHandle;
            sdfTex = TextureHandle.nullHandle;
            lightMapTex = TextureHandle.nullHandle;
            width = 0;
            height = 0;
        }
    }

    private class RadiancePipelinePass : ScriptableRenderPass
    {
        private readonly Settings settings;
        private readonly ShaderTagId shaderTag = new ShaderTagId("RadianceGBuffer");

        private static readonly int emissionMapID = Shader.PropertyToID("_RC_EmissionMap");
        private static readonly int transmittanceMapID = Shader.PropertyToID("_RC_TransmittanceMap");
        private static readonly int sdfMapID = Shader.PropertyToID("_RC_SDFMap");
        private static readonly int lightMapID = Shader.PropertyToID("_RC_LightMap");

        private static readonly int lightMapStepID = Shader.PropertyToID("_RC_LightMapStep");
        private static readonly int ambientColorID = Shader.PropertyToID("_RC_AmbientColor");

        private static readonly int jfaSeedInID = Shader.PropertyToID("_JFASeedIn");
        private static readonly int jfaSeedOutID = Shader.PropertyToID("_JFASeedOut");
        private static readonly int widthID = Shader.PropertyToID("_Width");
        private static readonly int heightID = Shader.PropertyToID("_Height");
        private static readonly int stepSizeID = Shader.PropertyToID("_StepSize");

        private static readonly int upperCascadeRadID = Shader.PropertyToID("_UpperCascadeRad");
        private static readonly int upperCascadeTransID = Shader.PropertyToID("_UpperCascadeTrans");
        private static readonly int lowerCascadeRadID = Shader.PropertyToID("_LowerCascadeRad");
        private static readonly int lowerCascadeTransID = Shader.PropertyToID("_LowerCascadeTrans");

        private static readonly int gBufferSizeID = Shader.PropertyToID("_GBufferSize");
        private static readonly int cascadeSizeID = Shader.PropertyToID("_CascadeSize");
        private static readonly int cascadeIndexID = Shader.PropertyToID("_CascadeIndex");
        private static readonly int numCascadesID = Shader.PropertyToID("_NumCascades");
        private static readonly int baseIntervalID = Shader.PropertyToID("_BaseInterval");

        public RadiancePipelinePass(Settings settings)
        {
            this.settings = settings;
        }

        private class ClearPassData
        {
        }

        private class GBufferPassData
        {
            public RendererListHandle rendererList;
            public int width;
            public int height;
            public Matrix4x4 viewMatrix;
            public Matrix4x4 projMatrix;
            public float lightMapStep;
            public Vector4 ambientColor;
        }

        private class SeedPassData
        {
            public ComputeShader compute;
            public int kernel;
            public TextureHandle transmittance;
            public TextureHandle emission;
            public TextureHandle seedOut;
            public int width;
            public int height;
        }

        private class FloodPassData
        {
            public ComputeShader compute;
            public int kernel;
            public TextureHandle seedIn;
            public TextureHandle seedOut;
            public int width;
            public int height;
            public int stepSize;
        }

        private class GenerateSDFPassData
        {
            public ComputeShader compute;
            public int kernel;
            public TextureHandle seedIn;
            public TextureHandle sdfOut;
            public int width;
            public int height;
        }

        private class RadianceCascadesPassData
        {
            public ComputeShader compute;
            public int traceKernel;
            public int resolveKernel;
            public TextureHandle emission;
            public TextureHandle transmittance;
            public TextureHandle radA;
            public TextureHandle radB;
            public TextureHandle transA;
            public TextureHandle transB;
            public TextureHandle lightMap;
            public int gBufferWidth;
            public int gBufferHeight;
            public int cascadeWidth;
            public int cascadeHeight;
            public int numCascades;
            public float baseInterval;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();

            RenderTextureDescriptor desc = cameraData.cameraTargetDescriptor;
            int baseWidth = desc.width;
            int baseHeight = desc.height;

            if (resourceData.activeColorTexture.IsValid())
            {
                TextureDesc activeDesc = renderGraph.GetTextureDesc(resourceData.activeColorTexture);
                if (activeDesc.width > 0 && activeDesc.height > 0)
                {
                    baseWidth = activeDesc.width;
                    baseHeight = activeDesc.height;
                }
            }

            int width = Mathf.Max(1, Mathf.RoundToInt(baseWidth * settings.resolutionScale));
            int height = Mathf.Max(1, Mathf.RoundToInt(baseHeight * settings.resolutionScale));

            desc.width = width;
            desc.height = height;
            desc.msaaSamples = 1;
            desc.depthBufferBits = 0;

            // 1. Allocate G-Buffer textures
            desc.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            TextureHandle emissionTex = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, desc, "_RC_EmissionMap", true, FilterMode.Bilinear, TextureWrapMode.Clamp);

            desc.graphicsFormat = GraphicsFormat.R8G8B8A8_UNorm;
            TextureHandle transmittanceTex = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, desc, "_RC_TransmittanceMap", false, FilterMode.Point, TextureWrapMode.Clamp);

            RenderTextureDescriptor depthDesc = desc;
            depthDesc.graphicsFormat = GraphicsFormat.None;
            depthDesc.depthBufferBits = 16;
            TextureHandle depthTex = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, depthDesc, "_RC_Depth", true, FilterMode.Point, TextureWrapMode.Clamp);

            RadianceFrameData radianceData = frameData.Create<RadianceFrameData>();
            radianceData.emissionTex = emissionTex;
            radianceData.transmittanceTex = transmittanceTex;
            radianceData.width = width;
            radianceData.height = height;

            // 2. Clear Transmittance to pure white (1, 1, 1, 1)
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<ClearPassData>("Clear Radiance Transmittance", out _))
            {
                builder.SetRenderAttachment(transmittanceTex, 0, AccessFlags.Write);
                builder.SetRenderFunc((ClearPassData data, RasterGraphContext context) =>
                {
                    context.cmd.ClearRenderTarget(false, true, Color.white);
                });
            }

            // 3. Render G-Buffer MRT (Emission + Transmittance)
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<GBufferPassData>("Radiance GBuffer MRT", out GBufferPassData passData))
            {
                builder.AllowGlobalStateModification(true);

                SortingSettings sortingSettings = new SortingSettings(cameraData.camera)
                {
                    criteria = SortingCriteria.CommonTransparent
                };
                DrawingSettings drawingSettings = new DrawingSettings(shaderTag, sortingSettings);
                FilteringSettings filteringSettings = new FilteringSettings(RenderQueueRange.all);

                RendererListParams listParams = new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings);
                passData.rendererList = renderGraph.CreateRendererList(listParams);
                passData.width = width;
                passData.height = height;
                passData.viewMatrix = cameraData.GetViewMatrix();
                passData.projMatrix = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true);
                passData.lightMapStep = settings.resolutionScale;
                passData.ambientColor = cameraData.isSceneViewCamera
                    ? new Vector4(0.35f, 0.35f, 0.4f, 1f)
                    : (Vector4)settings.ambientColor.linear;

                builder.UseRendererList(passData.rendererList);
                builder.SetRenderAttachment(emissionTex, 0, AccessFlags.Write);
                builder.SetRenderAttachment(transmittanceTex, 1, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(depthTex, AccessFlags.ReadWrite);

                builder.SetGlobalTextureAfterPass(emissionTex, emissionMapID);
                builder.SetGlobalTextureAfterPass(transmittanceTex, transmittanceMapID);

                builder.SetRenderFunc((GBufferPassData data, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(lightMapStepID, data.lightMapStep);
                    context.cmd.SetGlobalVector(ambientColorID, data.ambientColor);
                    context.cmd.SetViewProjectionMatrices(data.viewMatrix, data.projMatrix);
                    context.cmd.SetViewport(new Rect(0f, 0f, data.width, data.height));
                    context.cmd.DrawRendererList(data.rendererList);
                });
            }

            // 4. Jump Flood Algorithm -> 2D SDF (for secondary VFX, outlines & particle collision)
            if (settings.jfaCompute != null)
            {
                ComputeShader jfaCS = settings.jfaCompute;
                int seedKernel = jfaCS.FindKernel("CSSeedJFA");
                int floodKernel = jfaCS.FindKernel("CSFloodJFA");
                int sdfKernel = jfaCS.FindKernel("CSGenerateSDF");

                int groupsX = Mathf.CeilToInt(width / 8f);
                int groupsY = Mathf.CeilToInt(height / 8f);

                RenderTextureDescriptor jfaDesc = desc;
                jfaDesc.graphicsFormat = GraphicsFormat.R32G32B32A32_SFloat;
                jfaDesc.enableRandomWrite = true;

                TextureHandle jfaPing = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, jfaDesc, "_RC_JFAPing", false, FilterMode.Point, TextureWrapMode.Clamp);
                TextureHandle jfaPong = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, jfaDesc, "_RC_JFAPong", false, FilterMode.Point, TextureWrapMode.Clamp);

                RenderTextureDescriptor sdfDesc = desc;
                sdfDesc.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
                sdfDesc.enableRandomWrite = true;

                TextureHandle sdfTex = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, sdfDesc, "_RC_SDFMap", false, FilterMode.Bilinear, TextureWrapMode.Clamp);

                using (IComputeRenderGraphBuilder builder = renderGraph.AddComputePass<SeedPassData>("JFA Seed", out SeedPassData passData))
                {
                    passData.compute = jfaCS;
                    passData.kernel = seedKernel;
                    passData.transmittance = transmittanceTex;
                    passData.emission = emissionTex;
                    passData.seedOut = jfaPing;
                    passData.width = width;
                    passData.height = height;

                    builder.UseTexture(passData.transmittance, AccessFlags.Read);
                    builder.UseTexture(passData.emission, AccessFlags.Read);
                    builder.UseTexture(passData.seedOut, AccessFlags.Write);

                    builder.SetRenderFunc((SeedPassData data, ComputeGraphContext context) =>
                    {
                        context.cmd.SetComputeIntParam(data.compute, widthID, data.width);
                        context.cmd.SetComputeIntParam(data.compute, heightID, data.height);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, transmittanceMapID, data.transmittance);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, emissionMapID, data.emission);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, jfaSeedOutID, data.seedOut);
                        context.cmd.DispatchCompute(data.compute, data.kernel, groupsX, groupsY, 1);
                    });
                }

                TextureHandle readTex = jfaPing;
                TextureHandle writeTex = jfaPong;
                int startStep = Mathf.Max(1, Mathf.NextPowerOfTwo(Mathf.Max(width, height)) >> 1);

                for (int step = startStep; step >= 1; step >>= 1)
                {
                    using (IComputeRenderGraphBuilder builder = renderGraph.AddComputePass<FloodPassData>("JFA Flood", out FloodPassData passData))
                    {
                        passData.compute = jfaCS;
                        passData.kernel = floodKernel;
                        passData.seedIn = readTex;
                        passData.seedOut = writeTex;
                        passData.width = width;
                        passData.height = height;
                        passData.stepSize = step;

                        builder.UseTexture(passData.seedIn, AccessFlags.Read);
                        builder.UseTexture(passData.seedOut, AccessFlags.Write);

                        builder.SetRenderFunc((FloodPassData data, ComputeGraphContext context) =>
                        {
                            context.cmd.SetComputeIntParam(data.compute, widthID, data.width);
                            context.cmd.SetComputeIntParam(data.compute, heightID, data.height);
                            context.cmd.SetComputeIntParam(data.compute, stepSizeID, data.stepSize);
                            context.cmd.SetComputeTextureParam(data.compute, data.kernel, jfaSeedInID, data.seedIn);
                            context.cmd.SetComputeTextureParam(data.compute, data.kernel, jfaSeedOutID, data.seedOut);
                            context.cmd.DispatchCompute(data.compute, data.kernel, groupsX, groupsY, 1);
                        });
                    }

                    TextureHandle temp = readTex;
                    readTex = writeTex;
                    writeTex = temp;
                }

                using (IComputeRenderGraphBuilder builder = renderGraph.AddComputePass<GenerateSDFPassData>("Generate 2D SDF", out GenerateSDFPassData passData))
                {
                    passData.compute = jfaCS;
                    passData.kernel = sdfKernel;
                    passData.seedIn = readTex;
                    passData.sdfOut = sdfTex;
                    passData.width = width;
                    passData.height = height;

                    builder.UseTexture(passData.seedIn, AccessFlags.Read);
                    builder.UseTexture(passData.sdfOut, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(sdfTex, sdfMapID);

                    builder.SetRenderFunc((GenerateSDFPassData data, ComputeGraphContext context) =>
                    {
                        context.cmd.SetComputeIntParam(data.compute, widthID, data.width);
                        context.cmd.SetComputeIntParam(data.compute, heightID, data.height);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, jfaSeedInID, data.seedIn);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, sdfMapID, data.sdfOut);
                        context.cmd.DispatchCompute(data.compute, data.kernel, groupsX, groupsY, 1);
                    });
                }

                radianceData.sdfTex = sdfTex;
            }

            // 5. Radiance Cascades Solve (linear-marching, continuous Beer-Lambert RGB tint) -> _RC_LightMap
            if (settings.rcCompute != null)
            {
                int topBlockSize = 1 << settings.numCascades;
                int topProbeSpacing = 1 << (settings.numCascades - 1);

                int topProbesX = Mathf.CeilToInt((float)width / topProbeSpacing);
                int topProbesY = Mathf.CeilToInt((float)height / topProbeSpacing);

                int cascadeW = topProbesX * topBlockSize;
                int cascadeH = topProbesY * topBlockSize;

                GraphicsFormat radFormat = SystemInfo.IsFormatSupported(GraphicsFormat.B10G11R11_UFloatPack32, FormatUsage.LoadStore)
                    ? GraphicsFormat.B10G11R11_UFloatPack32
                    : GraphicsFormat.R16G16B16A16_SFloat;

                RenderTextureDescriptor cascadeRadDesc = new RenderTextureDescriptor(cascadeW, cascadeH, radFormat, 0)
                {
                    enableRandomWrite = true
                };

                RenderTextureDescriptor cascadeTransDesc = new RenderTextureDescriptor(cascadeW, cascadeH, GraphicsFormat.R8G8B8A8_UNorm, 0)
                {
                    enableRandomWrite = true
                };

                RenderTextureDescriptor lightMapDesc = new RenderTextureDescriptor(width, height, GraphicsFormat.R16G16B16A16_SFloat, 0)
                {
                    enableRandomWrite = true
                };

                TextureHandle radA = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, cascadeRadDesc, "_RC_CascadeRadA", false, FilterMode.Point, TextureWrapMode.Clamp);
                TextureHandle radB = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, cascadeRadDesc, "_RC_CascadeRadB", false, FilterMode.Point, TextureWrapMode.Clamp);

                TextureHandle transA = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, cascadeTransDesc, "_RC_CascadeTransA", false, FilterMode.Point, TextureWrapMode.Clamp);
                TextureHandle transB = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, cascadeTransDesc, "_RC_CascadeTransB", false, FilterMode.Point, TextureWrapMode.Clamp);

                TextureHandle lightMapTex = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, lightMapDesc, "_RC_LightMap", false, FilterMode.Bilinear, TextureWrapMode.Clamp);

                using (IComputeRenderGraphBuilder builder = renderGraph.AddComputePass<RadianceCascadesPassData>("Radiance Cascades Solve", out RadianceCascadesPassData passData))
                {
                    passData.compute = settings.rcCompute;
                    passData.traceKernel = settings.rcCompute.FindKernel("CSTraceCascade");
                    passData.resolveKernel = settings.rcCompute.FindKernel("CSResolve");
                    passData.emission = emissionTex;
                    passData.transmittance = transmittanceTex;
                    passData.radA = radA;
                    passData.radB = radB;
                    passData.transA = transA;
                    passData.transB = transB;
                    passData.lightMap = lightMapTex;
                    passData.gBufferWidth = width;
                    passData.gBufferHeight = height;
                    passData.cascadeWidth = cascadeW;
                    passData.cascadeHeight = cascadeH;
                    passData.numCascades = settings.numCascades;
                    passData.baseInterval = settings.baseInterval;

                    builder.UseTexture(passData.emission, AccessFlags.Read);
                    builder.UseTexture(passData.transmittance, AccessFlags.Read);
                    builder.UseTexture(passData.radA, AccessFlags.ReadWrite);
                    builder.UseTexture(passData.radB, AccessFlags.ReadWrite);
                    builder.UseTexture(passData.transA, AccessFlags.ReadWrite);
                    builder.UseTexture(passData.transB, AccessFlags.ReadWrite);
                    builder.UseTexture(passData.lightMap, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(lightMapTex, lightMapID);

                    builder.SetRenderFunc((RadianceCascadesPassData data, ComputeGraphContext context) =>
                    {
                        int rcGroupsX = data.cascadeWidth / 8;
                        int rcGroupsY = data.cascadeHeight / 8;

                        context.cmd.SetComputeIntParams(data.compute, gBufferSizeID, data.gBufferWidth, data.gBufferHeight);
                        context.cmd.SetComputeIntParams(data.compute, cascadeSizeID, data.cascadeWidth, data.cascadeHeight);
                        context.cmd.SetComputeIntParam(data.compute, numCascadesID, data.numCascades);
                        context.cmd.SetComputeFloatParam(data.compute, baseIntervalID, data.baseInterval);

                        TextureHandle upperRad = data.radA;
                        TextureHandle upperTrans = data.transA;
                        TextureHandle lowerRad = data.radB;
                        TextureHandle lowerTrans = data.transB;

                        for (int c = data.numCascades - 1; c >= 0; c--)
                        {
                            context.cmd.SetComputeIntParam(data.compute, cascadeIndexID, c);
                            context.cmd.SetComputeTextureParam(data.compute, data.traceKernel, emissionMapID, data.emission);
                            context.cmd.SetComputeTextureParam(data.compute, data.traceKernel, transmittanceMapID, data.transmittance);
                            context.cmd.SetComputeTextureParam(data.compute, data.traceKernel, upperCascadeRadID, upperRad);
                            context.cmd.SetComputeTextureParam(data.compute, data.traceKernel, upperCascadeTransID, upperTrans);
                            context.cmd.SetComputeTextureParam(data.compute, data.traceKernel, lowerCascadeRadID, lowerRad);
                            context.cmd.SetComputeTextureParam(data.compute, data.traceKernel, lowerCascadeTransID, lowerTrans);
                            context.cmd.DispatchCompute(data.compute, data.traceKernel, rcGroupsX, rcGroupsY, 1);

                            TextureHandle tempRad = upperRad;
                            upperRad = lowerRad;
                            lowerRad = tempRad;

                            TextureHandle tempTrans = upperTrans;
                            upperTrans = lowerTrans;
                            lowerTrans = tempTrans;
                        }

                        int lmGroupsX = Mathf.CeilToInt(data.gBufferWidth / 8f);
                        int lmGroupsY = Mathf.CeilToInt(data.gBufferHeight / 8f);

                        context.cmd.SetComputeTextureParam(data.compute, data.resolveKernel, upperCascadeRadID, upperRad);
                        context.cmd.SetComputeTextureParam(data.compute, data.resolveKernel, lightMapID, data.lightMap);
                        context.cmd.DispatchCompute(data.compute, data.resolveKernel, lmGroupsX, lmGroupsY, 1);
                    });
                }

                radianceData.lightMapTex = lightMapTex;
            }
        }
    }

    private class RadianceDebugPass : ScriptableRenderPass
    {
        private readonly Settings settings;

        private static readonly int sdfReadID = Shader.PropertyToID("_RC_SDFRead");
        private static readonly int sdfDebugOutID = Shader.PropertyToID("_RC_SDFDebugOut");
        private static readonly int widthID = Shader.PropertyToID("_Width");
        private static readonly int heightID = Shader.PropertyToID("_Height");
        private static readonly int debugModeID = Shader.PropertyToID("_DebugMode");
        private static readonly int maxDebugDistID = Shader.PropertyToID("_MaxDebugDistance");

        public RadianceDebugPass(Settings settings)
        {
            this.settings = settings;
        }

        private class DebugSDFComputeData
        {
            public ComputeShader compute;
            public int kernel;
            public TextureHandle sdfIn;
            public TextureHandle debugOut;
            public int width;
            public int height;
            public int mode;
            public float maxDist;
        }

        private class DebugBlitData
        {
            public TextureHandle source;
            public int srcWidth;
            public int srcHeight;
            public int destWidth;
            public int destHeight;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (settings.debugView == DebugView.None)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid() || !frameData.Contains<RadianceFrameData>())
                return;

            TextureDesc activeDesc = renderGraph.GetTextureDesc(resourceData.activeColorTexture);
            RadianceFrameData radianceData = frameData.Get<RadianceFrameData>();
            TextureHandle sourceToBlit = TextureHandle.nullHandle;

            if (settings.debugView == DebugView.Emission)
            {
                sourceToBlit = radianceData.emissionTex;
            }
            else if (settings.debugView == DebugView.Transmittance)
            {
                sourceToBlit = radianceData.transmittanceTex;
            }
            else if (settings.debugView == DebugView.LightMap && radianceData.lightMapTex.IsValid())
            {
                sourceToBlit = radianceData.lightMapTex;
            }
            else if ((settings.debugView == DebugView.SDFDistance || settings.debugView == DebugView.SDFDirection) &&
                     settings.jfaCompute != null && radianceData.sdfTex.IsValid())
            {
                RenderTextureDescriptor debugDesc = new RenderTextureDescriptor(radianceData.width, radianceData.height, GraphicsFormat.R8G8B8A8_UNorm, 0)
                {
                    enableRandomWrite = true
                };

                TextureHandle debugTex = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, debugDesc, "_RC_SDFDebug", false, FilterMode.Bilinear, TextureWrapMode.Clamp);

                using (IComputeRenderGraphBuilder builder = renderGraph.AddComputePass<DebugSDFComputeData>("SDF Debug Visualize", out DebugSDFComputeData passData))
                {
                    passData.compute = settings.jfaCompute;
                    passData.kernel = settings.jfaCompute.FindKernel("CSDebugSDF");
                    passData.sdfIn = radianceData.sdfTex;
                    passData.debugOut = debugTex;
                    passData.width = radianceData.width;
                    passData.height = radianceData.height;
                    passData.mode = settings.debugView == DebugView.SDFDistance ? 1 : 2;
                    passData.maxDist = settings.maxDebugSDFDistance;

                    builder.UseTexture(passData.sdfIn, AccessFlags.Read);
                    builder.UseTexture(passData.debugOut, AccessFlags.Write);

                    builder.SetRenderFunc((DebugSDFComputeData data, ComputeGraphContext context) =>
                    {
                        int groupsX = Mathf.CeilToInt(data.width / 8f);
                        int groupsY = Mathf.CeilToInt(data.height / 8f);

                        context.cmd.SetComputeIntParam(data.compute, widthID, data.width);
                        context.cmd.SetComputeIntParam(data.compute, heightID, data.height);
                        context.cmd.SetComputeIntParam(data.compute, debugModeID, data.mode);
                        context.cmd.SetComputeFloatParam(data.compute, maxDebugDistID, data.maxDist);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, sdfReadID, data.sdfIn);
                        context.cmd.SetComputeTextureParam(data.compute, data.kernel, sdfDebugOutID, data.debugOut);
                        context.cmd.DispatchCompute(data.compute, data.kernel, groupsX, groupsY, 1);
                    });
                }

                sourceToBlit = debugTex;
            }

            if (sourceToBlit.IsValid())
            {
                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<DebugBlitData>("Radiance Debug Blit", out DebugBlitData passData))
                {
                    passData.source = sourceToBlit;
                    passData.srcWidth = radianceData.width;
                    passData.srcHeight = radianceData.height;
                    passData.destWidth = activeDesc.width;
                    passData.destHeight = activeDesc.height;

                    builder.UseTexture(passData.source, AccessFlags.Read);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc((DebugBlitData data, RasterGraphContext context) =>
                    {
                        context.cmd.SetViewport(new Rect(0f, 0f, data.destWidth, data.destHeight));

                        RTHandle sourceRT = data.source;
                        float scaleX = (sourceRT != null && sourceRT.rt != null && sourceRT.rt.width > 0)
                            ? (float)data.srcWidth / sourceRT.rt.width
                            : 1f;
                        float scaleY = (sourceRT != null && sourceRT.rt != null && sourceRT.rt.height > 0)
                            ? (float)data.srcHeight / sourceRT.rt.height
                            : 1f;

                        Vector4 scaleBias = SystemInfo.graphicsUVStartsAtTop
                            ? new Vector4(scaleX, -scaleY, 0f, scaleY)
                            : new Vector4(scaleX, scaleY, 0f, 0f);

                        Blitter.BlitTexture(context.cmd, data.source, scaleBias, 0f, false);
                    });
                }
            }
        }
    }
}