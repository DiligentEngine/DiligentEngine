using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// One view's whole chain: the prepass, the forward, the sky, the post stack, the overlays and
/// the debug work.
public sealed partial class RenderFrame
{
    private void DeclareView(int index, RGHandle atlasHandle, bool atlasActive,
        RGHandle probePrefiltered, bool probeActive, int frameGlobalResourceEnd)
    {
        RenderView view = m_views.At(index);
        TextureViewHandle target = view.Target;
        if (!target.IsValid)
        {
            return;
        }

        int viewResourceBase = m_graph.Resources.Length;
        uint viewIndex = (uint)index;

        // The view's between frame state lives in its history slot, found by its key rather
        // than its place in the list, which a render texture drawn only on some frames shifts.
        // A slot new to this view starts clean, and so does a view drawn from another camera
        // than last frame (a cut).
        uint historySlot = HistorySlotFor(view.Settings.HistoryKey, viewIndex,
            out bool historyFresh, view.Settings.CameraKey);
        if (historyFresh)
        {
            m_taa?.InvalidateHistory(historySlot);
            m_ssr?.InvalidateHistory(historySlot);
            m_ssgi?.InvalidateHistory(historySlot);
            m_exposurePass?.InvalidateHistory(historySlot);
        }

        // Each distinct target is imported ONCE, so the graph orders and barriers every view
        // writing it as one resource. The first view to a target clears it; a later one loads,
        // preserving the earlier views' regions.
        RGHandle colorHandle = RGHandle.Invalid;
        bool found = false;
        foreach (TargetImport import in CollectionsMarshal.AsSpan(m_imported))
        {
            if (import.Target == target)
            {
                colorHandle = import.Handle;
                found = true;
                break;
            }
        }

        if (!found)
        {
            // A backbuffer, whose texture is null, is left alone: the host brought it into the
            // render state and will present it, so the graph touches no barrier. An offscreen
            // target the graph barriers from its current state through the render state to
            // whatever final one the caller then samples or copies from.
            ViewSettings settings = view.Settings;
            colorHandle = m_graph.ImportTarget("forward.color", settings.TargetTexture, target,
                settings.TargetFinalState, settings.TargetCurrentState);
            if (settings.TargetAlternateView.IsValid)
            {
                m_graph.SetAlternateView(colorHandle, settings.TargetAlternateView);
            }
            m_imported.Add(new TargetImport
            {
                Target = target,
                Handle = colorHandle,
                Width = view.OutputWidth,
                Height = view.OutputHeight,
                Format = view.TargetFormat,
            });
        }

        // A view drawn at a scene size of its own renders the whole chain into a scene sized
        // image of the target's format, every pass unchanged at that size, and a last pass
        // scales the finished image into the view's rectangle of the real target
        // (DeclareScaledPresent), which is where the target's clear then happens.
        RGHandle targetHandle = colorHandle;
        bool clearTarget = !found;
        bool scaled = view.IsScaled && (m_tonemap != null);
        // A camera that blends encoded draws its post tonemap pass through the target's UNORM
        // twin; an intermediate standing in for the target is made with one.
        bool encodedBlending = view.Settings.EncodedBlending
            && TextureFormats.IsSrgb(view.TargetFormat);
        if (scaled)
        {
            colorHandle = m_graph.CreateTransient("view.scene",
                IntermediateDesc(view, encodedBlending));
        }

        bool clearColor = scaled || clearTarget;

        // The cluster build is declared before the forward, so the graph orders the binning
        // write ahead of the shading's read. The view index isolates the per view buffers.
        ClusterBinding cluster = new ClusterBinding();
        if (m_clusters != null)
        {
            cluster = m_clusters.DeclareBuild(m_graph, view, m_frameIndex, viewIndex);
        }

        ShadowBinding shadow = m_viewShadows[index];

        // The atlas is frame global, one pass for every view, so every view depends on it.
        shadow.AtlasHandle = atlasHandle;
        shadow.AtlasValid = atlasActive;

        SceneShadowContext? sceneContext = (m_viewSceneIndex[index] >= 0)
            ? m_sceneShadowPool[m_viewSceneIndex[index]]
            : null;

        // This view's scene's probe range, the records being the scenes' ranges concatenated.
        ProbeRange probeRange = new ProbeRange();
        if ((m_probeSystem != null) && probeActive && (view.Scene != null))
        {
            probeRange = m_probeSystem.RangeFor(view.Scene);
        }

        // This view's SCENE's environment products for the shading to sample and the graph to
        // order; the lookup table is the shared piece.
        IblBinding ibl = new IblBinding();
        IblContext? viewIbl = sceneContext?.Ibl;
        if (viewIbl != null)
        {
            ibl.PrefilterHandle = viewIbl.PrefilterHandle;
            ibl.BrdfHandle = m_ibl!.BrdfHandle;
            ibl.ShHandle = viewIbl.ShHandle;
            ibl.ShBuffer = viewIbl.ShBuffer;
            ibl.PrefilterView = viewIbl.PrefilterView;
            ibl.BrdfView = m_ibl.BrdfView;
            ibl.MaxLod = IBLSystem.MaxLod;
            ibl.Generation = viewIbl.Generation;
            ibl.Valid = true;
        }

        // Multisampling engages only on the HIGH DYNAMIC RANGE path, where it resolves into a
        // single sampled image the post stack consumes. Without the tone map the forward writes
        // the final target directly, where a multisampled depth would not match, so it stays
        // single sampled.
        byte msaaSamples = ((m_msaaResolve != null) && (m_tonemap != null)
            && (view.Settings.Post.MsaaSamples > 1))
            ? view.Settings.Post.MsaaSamples
            : (byte)1;

        RGTextureDesc MsaaDesc(TextureFormat format, uint width, uint height)
        {
            RGTextureDesc desc = new RGTextureDesc(format, width, height);
            desc.SampleCount = msaaSamples;
            return desc;
        }

        // The per view depth, shared by the forward and the sky, which depth tests against it.
        RGHandle depth = m_graph.CreateTransient("forward.depth",
            MsaaDesc(m_pass.DepthFormat, view.Width, view.Height));
        RGHandle normalTarget = m_graph.CreateTransient("forward.normal",
            MsaaDesc(RenderFormats.GNormal, view.Width, view.Height));
        RGHandle velocityTarget = m_graph.CreateTransient("forward.velocity",
            MsaaDesc(RenderFormats.GVelocity, view.Width, view.Height));
        RGHandle materialTarget = m_graph.CreateTransient("forward.material",
            MsaaDesc(RenderFormats.GMaterial, view.Width, view.Height));

        // The diffuse albedo, which screen space GI tints the bounce it gathers by.
        RGHandle albedoTarget = m_graph.CreateTransient("forward.albedo",
            MsaaDesc(RenderFormats.GAlbedo, view.Width, view.Height));

        // The depth a SINGLE SAMPLED overlay tests against after the post stack: the scene's
        // own when multisampling is off, but the resolved one when it is on, a single sampled
        // overlay having no way to test a multisampled attachment.
        RGHandle overlayDepth = depth;

        ViewPostConfig post = view.Settings.Post;

        // The jitter offsets the projection so the temporal resolve accumulates subsamples. It
        // is applied BEFORE the matrix is read, so the prepass, the forward and the sky all use
        // the SAME jittered one: a mismatch would break the early rejection.
        Float4x4 unjitteredViewProj = view.Camera.ViewProjection;

        // The sky's own view-projection. A perspective view's is the view's; an orthographic
        // view's rays are parallel, which would paint the whole background one colour, so the
        // sky draws as a 60 degree perspective with the same view would see it, and its motion
        // comes from that stand-in turning.
        Float4x4 skyViewProj = SkyProjection.SkyViewProjection(view.Camera);

        // GPU picking: a view whose viewport has pending requests re-emits its draws as id
        // writers into per request rect sized targets. Declared BEFORE the jitter below moves
        // the camera: a pick must see the unjittered pixel grid, or a one texel crop slides by
        // up to half a pixel.
        if ((m_pick != null) && (view.Settings.ViewportKey != null)
            && (m_pick.PendingCount(view.Settings.ViewportKey) > 0))
        {
            _ = m_pick.DeclarePasses(m_graph, view.Settings.ViewportKey, view.Camera.View,
                view.Camera.Projection, view.ViewportWidth, view.ViewportHeight,
                m_pass.DepthFormat, m_frameIndex, m_pickRecord, view);
        }

        Float2 jitter = new Float2(0.0f, 0.0f);
        if (post.TaaEnabled && (m_taa != null))
        {
            jitter = TaaJitter.HaltonJitter(m_jitterIndex, view.Width, view.Height);
            view.ApplyProjectionJitter(jitter.X, jitter.Y);
            m_anyViewTaa = true;
        }

        // This view's previous matrix and jitter, for the motion vectors; nothing moves on
        // first sight. This frame's are recorded for the next.
        Float4x4 currentViewProj = view.Camera.ViewProjection;
        int slot = (int)historySlot;
        Float4x4 prevViewProj = (!historyFresh && (slot < m_prevViewProj.Count))
            ? m_prevViewProj[slot] : currentViewProj;
        while (m_curViewProj.Count <= slot)
        {
            m_curViewProj.Add(currentViewProj);
        }

        m_curViewProj[slot] = currentViewProj;

        Float4x4 prevSkyViewProj = (!historyFresh && (slot < m_prevSkyViewProj.Count))
            ? m_prevSkyViewProj[slot] : skyViewProj;
        while (m_curSkyViewProj.Count <= slot)
        {
            m_curSkyViewProj.Add(skyViewProj);
        }

        m_curSkyViewProj[slot] = skyViewProj;

        Float2 prevJitter = (!historyFresh && (slot < m_prevJitter.Count))
            ? m_prevJitter[slot] : jitter;
        while (m_curJitter.Count <= slot)
        {
            m_curJitter.Add(jitter);
        }

        m_curJitter[slot] = jitter;

        // The depth prepass: opaque only, clearing and writing the camera depth so the forward
        // shades each opaque pixel once. Declared before the forward, which loads it.
        _ = m_graph.AddRenderPass("depth.prepass", builder =>
        {
            _ = builder.SetDepthTarget(depth, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetViewport(view.ViewportX, view.ViewportY, view.ViewportWidth,
                view.ViewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
                RecordDepthPrepass(encoder, view, m_registry, viewIndex));
        });

        // The visible sky, declared into a colour target after the forward.
        void DeclareSky(RGHandle colorTarget, RGHandle skyVelocityTarget,
            TextureFormat colorFormat)
        {
            if ((m_sky == null) || (viewIbl == null))
            {
                return;
            }

            // The ray is reconstructed from the UNJITTERED matrix. The background is at
            // infinity, so jittering its sampling buys no antialiasing worth having and makes
            // it oscillate below a pixel each frame, which the temporal resolve can only partly
            // cancel. Unjittered leaves a still camera's sky still; the pass still writes a
            // geometric motion vector, so a rotation reprojects.
            Float4x4 invViewProj = Inverse(skyViewProj);

            // The crisp disc is for the untextured skies; a textured environment carries its
            // own.
            float skySunIntensity = viewIbl.HasSunDisc ? viewIbl.Sky.SunIntensity : 0.0f;

            // An orthographic view's stand-in is unjittered both frames: no jitter to remove.
            bool standIn = view.Camera.IsOrthographic;

            m_sky.DeclareSky(m_graph, colorTarget, skyVelocityTarget, depth,
                viewIbl.EnvHandle, viewIbl.EnvView, colorFormat, m_pass.DepthFormat,
                invViewProj, standIn ? prevSkyViewProj : prevViewProj,
                standIn ? new Float2(0, 0) : jitter, standIn ? new Float2(0, 0) : prevJitter,
                view.Camera.Position, viewIbl.Sky.BackgroundIntensity, viewIbl.SunDir,
                viewIbl.Sky.SunAngularSize, new Float3(1.0f, 0.98f, 0.92f), skySunIntensity,
                view.ViewportX, view.ViewportY, view.ViewportWidth, view.ViewportHeight,
                m_frameIndex, viewIndex, viewIbl.Uid, msaaSamples);
        }

        // A semantic debug view blits the scene RAW, the tone map having no business grading an
        // encoded term. Set on the tone mapped path; invalid means there is no blit to do.
        RGHandle debugSemanticSource = RGHandle.Invalid;

        if (m_tonemap != null)
        {
            // The forward renders linear high range into a transient, and the tone map resolves
            // it into the final image.
            RGHandle hdr = m_graph.CreateTransient("forward.hdr",
                MsaaDesc(TonemapPass.HdrFormat, view.Width, view.Height));

            m_pass.DeclarePass(view, m_registry, m_graph, m_frameIndex, viewIndex, hdr, depth,
                true, TonemapPass.HdrFormat, normalTarget, velocityTarget, materialTarget,
                albedoTarget, prevViewProj, jitter, prevJitter, cluster, shadow, ibl,
                LoadOp.Load, default, probePrefiltered, probeActive, probeRange.Base,
                probeRange.Count);

            DeclareSky(hdr, velocityTarget, TonemapPass.HdrFormat);

            // The resolve: the opaque work and the sky wrote the multisampled targets, so the
            // colour resolves through the hardware and the depth and auxiliaries through a
            // first sample pass, and the WHOLE post stack then runs single sampled exactly as
            // it does without multisampling. With one sample the handles alias the originals
            // and no resolve pass is emitted at all.
            RGHandle postHdr = hdr;
            RGHandle postDepth = depth;
            RGHandle postNormal = normalTarget;
            RGHandle postVelocity = velocityTarget;
            RGHandle postMaterial = materialTarget;
            RGHandle postAlbedo = albedoTarget;
            debugSemanticSource = hdr;

            if (msaaSamples > 1)
            {
                postHdr = m_graph.CreateTransient("forward.hdr.resolved",
                    new RGTextureDesc(TonemapPass.HdrFormat, view.Width, view.Height));
                RGHandle msaaHdr = hdr;
                RGHandle resolvedHdr = postHdr;

                // An EMPTY pass: the multisampled colour loads and resolves at the pass's end
                // through the fixed function resolve attachment. No draws, and never a blit.
                _ = m_graph.AddRenderPass("msaa.colorResolve", builder =>
                {
                    _ = builder.SetColorTarget(0, msaaHdr, LoadOp.Load, StoreOp.Store);
                    _ = builder.SetResolveTarget(0, resolvedHdr);
                    _ = builder.NeverCull();
                    _ = builder.SetExecute(encoder => { });
                });

                MsaaResolveOutputs resolved = m_msaaResolve!.DeclareResolve(m_graph, depth,
                    normalTarget, velocityTarget, materialTarget, albedoTarget,
                    m_pass.DepthFormat, view.Width, view.Height);
                postDepth = resolved.Depth;
                postNormal = resolved.Normal;
                postVelocity = resolved.Velocity;
                postMaterial = resolved.Material;
                postAlbedo = resolved.Albedo;
                overlayDepth = postDepth;
                debugSemanticSource = postHdr;
            }

            // The decals reconstruct the world position from the depth and blend into the lit
            // image. AFTER the resolve, so they sample the SINGLE SAMPLED depth rather than the
            // multisampled attachment, which some backends forbid sampling at all, and the
            // first sample's depth is the resolved depth anyway. Still BEFORE the reflections
            // and the temporal resolve, so decals feed the one and are steadied by the other.
            if ((m_decalPass != null) && (view.Scene != null))
            {
                m_decalPass.DeclareDecals(m_graph, postHdr, postDepth, view.Scene.Decals,
                    currentViewProj, view.Width, view.Height, view.ViewportX, view.ViewportY,
                    view.ViewportWidth, view.ViewportHeight, 1);
            }

            // The bounce, BEFORE the reflections, so a reflection sees it. Where a ray hits,
            // the bounce (tinted by the albedo) replaces the ambient the forward lit with, so
            // the composite is given that ambient: the same SH sky, dimmer and flat fill. It
            // produces a fresh image the rest of the chain consumes.
            RGHandle sceneHdr = postHdr;
            if ((m_ssgi != null) && post.SsgiEnabled)
            {
                SsgiParams parameters = new SsgiParams
                {
                    Intensity = post.SsgiIntensity,

                    // The view's budget (a quality level's tier).
                    RayCount = System.Math.Clamp((int)post.SsgiRayCount, 1, 4),
                    MaxSteps = System.Math.Max((int)post.SsgiMaxSteps, 1),
                };

                SsgiSky sky = new SsgiSky();

                // The forward's own test for shading with the scene's environment.
                if (ibl.Valid && ibl.ShBuffer.IsValid && ibl.PrefilterView.IsValid
                    && ibl.BrdfView.IsValid)
                {
                    sky.ShBuffer = ibl.ShBuffer;
                    sky.ShHandle = ibl.ShHandle;
                    sky.Generation = ibl.Generation;
                }

                if (view.Scene != null)
                {
                    sky.Ambient = view.Scene.Ambient;
                    sky.IblDiffuse = view.Scene.Sky.IblDiffuseIntensity;
                }

                sky.ViewToWorld = Inverse(view.Camera.View);
                sceneHdr = m_ssgi.DeclareSsgi(m_graph, sceneHdr, postDepth, postNormal,
                    postVelocity, postAlbedo, sky, view.Width, view.Height, view.ViewportX,
                    view.ViewportY, view.ViewportWidth, view.ViewportHeight,
                    Inverse(view.Camera.Projection), view.Camera.Projection, parameters,
                    historySlot, m_noiseFrame);
            }

            // The reflections, after the decals and before the occlusion and the temporal
            // resolve, so the march is steadied by the latter. They read the roughness to gate
            // and fade, and lerp over the environment's specular where they hit.
            if ((m_ssr != null) && post.SsrEnabled)
            {
                // The view's enable, intensity and step budget over the frame wide settings (a
                // lower frame wide step count, a debug panel's, stands).
                SsrParams parameters = m_ssrParams;
                parameters.Intensity = post.SsrIntensity;
                parameters.MaxSteps = System.Math.Min(parameters.MaxSteps,
                    System.Math.Max((int)post.SsrMaxSteps, 1));
                sceneHdr = m_ssr.DeclareSsr(m_graph, sceneHdr, postDepth, postNormal,
                    postMaterial, postVelocity, view.Width, view.Height, view.ViewportX,
                    view.ViewportY, view.ViewportWidth, view.ViewportHeight,
                    Inverse(view.Camera.Projection), view.Camera.Projection, parameters,
                    historySlot);
            }

            // The occlusion, computed from the opaque depth and normal BEFORE the temporal
            // resolve and multiplied in there, so the resolve steadies it. Applying it after
            // would wobble: it is computed from the jittered buffers and shifts each frame.
            AoMode viewAoMode = (AoMode)post.AoMode;
            bool aoActive = (viewAoMode != AoMode.Off) || (m_aoDebug != 0);

            // The debug view needs something to generate.
            AoMode aoMode = (viewAoMode != AoMode.Off) ? viewAoMode : AoMode.GTAO;

            RGHandle aoHandle = RGHandle.Invalid;
            if ((m_ao != null) && aoActive)
            {
                aoHandle = m_ao.DeclareAo(m_graph, postDepth, postNormal, view.Width,
                    view.Height, view.ViewportX, view.ViewportY, view.ViewportWidth,
                    view.ViewportHeight, Inverse(view.Camera.Projection),
                    view.Camera.Projection, post.AoRadius, post.AoIntensity, m_frameIndex,
                    aoMode, new AoBudget(post.SsaoSamples, post.GtaoSlices, post.GtaoSteps),
                    m_aoDebug);
            }

            bool showAo = aoHandle.IsValid && (m_aoDebug != 0);
            RGHandle litHdr = sceneHdr;
            if (aoHandle.IsValid && (viewAoMode != AoMode.Off) && (m_aoDebug == 0))
            {
                litHdr = m_ao!.DeclareApply(m_graph, sceneHdr, aoHandle, view.Width,
                    view.Height, post.AoStrength);
            }

            // The temporal resolve on the opaque, sky and occlusion image. The blended work
            // then composites on the RESOLVED one, so it is never accumulated, and so never
            // ghosts, nor jittered, and so never wobbles.
            RGHandle sceneColor = litHdr;
            if (post.TaaEnabled && (m_taa != null))
            {
                sceneColor = m_taa.DeclareTaa(m_graph, litHdr, postVelocity, postDepth,
                    historySlot, view.Width, view.Height, view.ViewportX, view.ViewportY,
                    view.ViewportWidth, view.ViewportHeight, post.TaaBlend, post.TaaGamma,
                    m_taaMotionScale, view.Camera.NearPlane, view.Camera.FarPlane,
                    view.Camera.IsOrthographic);
            }

            // The blended work AFTER the resolve, into the resolved image, with the UNJITTERED
            // projection: colour only, depth read only against the opaque depth, back to front.
            m_pass.DeclareTransparent(view, m_registry, m_graph, m_frameIndex, viewIndex,
                sceneColor, postDepth, TonemapPass.HdrFormat, unjitteredViewProj, prevViewProj,
                jitter, prevJitter, cluster, shadow, ibl, probeRange.Base, probeRange.Count);

            // The distortion AFTER the blended work, which it bends with everything behind it,
            // and before bloom and the tone map, which then see the bent picture. Nothing is
            // declared when the view has nothing that distorts.
            if (m_distortion != null)
            {
                RGHandle offsets = m_pass.DeclareDistortion(view, m_registry, m_graph,
                    m_frameIndex, viewIndex, postDepth, unjitteredViewProj, prevViewProj);
                sceneColor = m_distortion.DeclareApply(m_graph, sceneColor, offsets, postDepth,
                    view.Width, view.Height, view.ViewportX, view.ViewportY, view.ViewportWidth,
                    view.ViewportHeight);
            }

            RGHandle bloomHandle = RGHandle.Invalid;
            if ((m_bloom != null) && post.BloomEnabled && (post.BloomIntensity > 0.0f))
            {
                bloomHandle = m_bloom.DeclareBloom(m_graph, sceneColor, view.Width,
                    view.Height, post.BloomThreshold, post.BloomKnee, post.BloomMaxLevels);
            }

            float bloomStrength = bloomHandle.IsValid ? post.BloomIntensity : 0.0f;

            // A valid binding even when it is off.
            RGHandle bloomTexture = bloomHandle.IsValid ? bloomHandle : sceneColor;

            // The occlusion is already applied, so the tone map only needs the handle for its
            // debug view.
            RGHandle aoTexture = aoHandle.IsValid ? aoHandle : sceneColor;

            // Map the tone map's fullscreen coordinates onto this view's sub rectangle of the
            // full size image, so a split screen view resolves its own region.
            float fullWidth = view.Width;
            float fullHeight = view.Height;
            Float2 uvScale = new Float2(view.ViewportWidth / fullWidth,
                view.ViewportHeight / fullHeight);
            Float2 uvOffset = new Float2(view.ViewportX / fullWidth,
                view.ViewportY / fullHeight);

            // The fallback antialiasing runs AFTER the tone map, into the final image, and is
            // NEVER stacked with the temporal one, which already resolves the aliasing.
            bool fxaa = (m_fxaa != null) && post.FxaaEnabled && !post.TaaEnabled;
            RGHandle tonemapOut = fxaa
                ? m_graph.CreateTransient("post.ldr", IntermediateDesc(view, encodedBlending))
                : colorHandle;

            // The eye adaptation measures and adapts the pre tone map image into this view's
            // single pixel, and the tone map then reads the adapted value along a graph edge.
            TonemapAutoExposure autoExposure = new TonemapAutoExposure();
            if (post.AutoExposure && (m_exposurePass != null))
            {
                ExposureResult adapted = m_exposurePass.DeclareExposure(m_graph, sceneColor,
                    historySlot, m_frameIndex, uvScale, uvOffset, m_deltaSeconds,
                    post.AutoExposureSpeed,
                    (view.Scene != null) ? view.Scene.SceneSerial : 0);
                autoExposure.Enabled = adapted.View.IsValid;
                autoExposure.Handle = adapted.Handle;
                autoExposure.View = adapted.View;
                autoExposure.Generation = adapted.Generation;
                autoExposure.Key = post.AutoExposureKey;
                autoExposure.MinExposure = post.AutoExposureMin;
                autoExposure.MaxExposure = post.AutoExposureMax;
            }

            TonemapGrading grading = new TonemapGrading
            {
                View = post.GradingLut,
                Uid = post.GradingLutUid,
                LutSize = post.GradingLutSize,
                Intensity = post.GradingIntensity,
            };

            m_tonemap.DeclareTonemap(m_graph, sceneColor, bloomTexture, aoTexture, tonemapOut,
                fxaa || clearColor, view.Settings.Clear, view.TargetFormat, view.ViewportX,
                view.ViewportY, view.ViewportWidth, view.ViewportHeight, m_frameIndex,
                viewIndex, post.Exposure, bloomStrength, uvScale, uvOffset, 0.0f, showAo,
                post.AgxTonemap, !post.TaaEnabled, autoExposure, grading, false,
                ContentRotation.None, post.Fade);

            // The world space interface draws BETWEEN the tone map and the fallback
            // antialiasing: its authored colours survive, the antialiasing not grading, and its
            // silhouettes are smoothed. It renders single sampled, so it tests the RESOLVED
            // depth; the multisampled one would not match its target.
            RGHandle uiTarget = fxaa ? tonemapOut : colorHandle;
            m_pass.DeclarePostTonemapUI(view, m_registry, m_graph, m_frameIndex, viewIndex,
                uiTarget, postDepth, view.TargetFormat, unjitteredViewProj, prevViewProj,
                encodedBlending && m_graph.HasAlternateView(uiTarget));

            if (fxaa)
            {
                Float2 texel = new Float2(1.0f / fullWidth, 1.0f / fullHeight);
                m_fxaa!.DeclareFxaa(m_graph, tonemapOut, colorHandle, clearColor,
                    view.Settings.Clear, view.TargetFormat, view.ViewportX, view.ViewportY,
                    view.ViewportWidth, view.ViewportHeight, m_frameIndex, viewIndex, texel,
                    uvScale, uvOffset, post.FxaaSubpixel);
            }
        }
        else
        {
            // No tone map: the forward writes the final target directly. This path is the
            // fallback for a tone map that failed to start, and it draws no distortion: the
            // bend reads the image it would write, which here is the target itself.
            m_pass.DeclarePass(view, m_registry, m_graph, m_frameIndex, viewIndex, colorHandle,
                depth, clearColor, view.TargetFormat, normalTarget, velocityTarget,
                materialTarget, albedoTarget, prevViewProj, jitter, prevJitter, cluster, shadow,
                ibl, LoadOp.Load, default, probePrefiltered, probeActive, probeRange.Base,
                probeRange.Count);

            DeclareSky(colorHandle, velocityTarget, view.TargetFormat);

            m_pass.DeclareTransparent(view, m_registry, m_graph, m_frameIndex, viewIndex,
                colorHandle, depth, view.TargetFormat, unjitteredViewProj, prevViewProj, jitter,
                prevJitter, cluster, shadow, ibl, probeRange.Base, probeRange.Count);

            m_pass.DeclarePostTonemapUI(view, m_registry, m_graph, m_frameIndex, viewIndex,
                colorHandle, depth, view.TargetFormat, unjitteredViewProj, prevViewProj,
                encodedBlending && m_graph.HasAlternateView(colorHandle));
        }

        DeclareDebugBlit(view, viewIndex, colorHandle, debugSemanticSource, viewResourceBase,
            frameGlobalResourceEnd);
        DeclareSceneOverlays(view, colorHandle, unjitteredViewProj);
        DeclareViewDebugDraw(view, viewIndex, colorHandle, overlayDepth, unjitteredViewProj);
        if (scaled)
        {
            DeclareScaledPresent(view, viewIndex, colorHandle, targetHandle, clearTarget);
        }
    }

    /// A scaled view's finished image (its shown part, for a crop) scaled, filtered, and turned
    /// as its scene size says, into its rectangle of the real target: the tone map's fullscreen
    /// pass as a plain copy. The first view to the target clears it, black, which is the bars a
    /// letterbox leaves.
    private void DeclareScaledPresent(RenderView view, uint viewIndex, RGHandle sceneImage,
        RGHandle target, bool clearTarget)
    {
        m_tonemap!.DeclareTonemap(m_graph, sceneImage, sceneImage, sceneImage, target,
            clearTarget, ClearColor.Black, view.TargetFormat, view.OutputViewportX,
            view.OutputViewportY, view.OutputViewportWidth, view.OutputViewportHeight,
            m_frameIndex, viewIndex, 1.0f, 0.0f,
            new Float2(view.Settings.Scene.SourceWidth, view.Settings.Scene.SourceHeight),
            new Float2(view.Settings.Scene.SourceX, view.Settings.Scene.SourceY), 0.0f, false,
            false, false, null, null, true, view.Settings.Scene.Rotation);
    }

    /// The editor's debug view: overwrites this view's sub rectangle with the chosen resource.
    /// Declared BEFORE the overlays, so the gizmos and the text stay above the visualisation.
    /// An image of the target's format at the view's size, standing in for the target until a
    /// later pass copies it there; with the format's twin as an alternate view when the view's
    /// post tonemap pass draws through it.
    private static RGTextureDesc IntermediateDesc(RenderView view, bool encodedBlending)
    {
        RGTextureDesc desc = new RGTextureDesc(view.TargetFormat, view.Width, view.Height);
        if (encodedBlending)
        {
            desc.AlternateViewFormat = TextureFormats.SrgbTwin(view.TargetFormat);
        }

        return desc;
    }

    private void DeclareDebugBlit(RenderView view, uint viewIndex, RGHandle colorHandle,
        RGHandle debugSemanticSource, int viewResourceBase, int frameGlobalResourceEnd)
    {
        if (m_debugBlit == null)
        {
            return;
        }

        ViewDebugView? debug = view.Settings.Debug;
        if (debug == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(debug.Resource) && (debug.Semantic != ViewDebugSemantic.Off)
            && debugSemanticSource.IsValid)
        {
            // The shading already encoded the term into the colour, so it is shown untouched.
            ViewDebugView raw = new ViewDebugView();
            m_debugBlit.DeclareDebugBlit(m_graph, debugSemanticSource, colorHandle,
                view.TargetFormat, view.ViewportX, view.ViewportY, view.ViewportWidth,
                view.ViewportHeight, m_frameIndex, viewIndex, view.Width, view.Height, false,
                raw);
            return;
        }

        if (string.IsNullOrEmpty(debug.Resource))
        {
            return;
        }

        // This view's OWN range first, the names repeating per view, then the frame global
        // prefix.
        int foundIndex = FindDebugResource(debug.Resource, viewResourceBase,
            m_graph.Resources.Length);
        if (foundIndex < 0)
        {
            foundIndex = FindDebugResource(debug.Resource, 0, frameGlobalResourceEnd);
        }

        if (foundIndex < 0)
        {
            return;
        }

        RenderGraphResource resource = m_graph.Resources[foundIndex]!;

        // A multisampled source cannot be loaded through a plain binding; its resolved twin is
        // in the list instead.
        if (resource.TextureDesc.SampleCount > 1)
        {
            return;
        }

        RGHandle handle = resource.Handle;
        m_debugBlit.DeclareDebugBlit(m_graph, handle, colorHandle, view.TargetFormat,
            view.ViewportX, view.ViewportY, view.ViewportWidth, view.ViewportHeight,
            m_frameIndex, viewIndex, resource.TextureDesc.Width, resource.TextureDesc.Height,
            TextureFormats.IsDepthFormat(resource.TextureDesc.Format), debug);
    }

    /// The index of a named, blittable transient within a range of the graph's resources, or a
    /// negative when there is none.
    private int FindDebugResource(string name, int first, int last)
    {
        ReadOnlySpan<RenderGraphResource?> resources = m_graph.Resources;
        for (int r = first; (r < last) && (r < resources.Length); r++)
        {
            RenderGraphResource? resource = resources[r];
            if (resource == null)
            {
                continue;
            }

            if ((resource.ResourceType != RGResourceType.Texture)
                || (resource.Lifetime != RGResourceLifetime.Transient))
            {
                continue;
            }

            if ((resource.TextureDesc.Width == 0) || (resource.TextureDesc.Height == 0))
            {
                continue;
            }

            if (resource.Name == name)
            {
                return r;
            }
        }

        return -1;
    }

    /// The scene tier overlays: ONE shared load op pass on this view's final image, after the
    /// post stack so nothing smears or grades it, and before the debug drawing so the gizmos
    /// and the diagnostics stay on top.
    private void DeclareSceneOverlays(RenderView view, RGHandle colorHandle,
        Float4x4 unjitteredViewProj)
    {
        if ((m_sceneOverlays == null) || (m_sceneOverlays.Count == 0)
            || !view.Settings.SceneOverlays)
        {
            return;
        }

        // A stencil attachment for the overlays' fills: a transient cleared to nought, in a
        // format the device was probed for, which the sources check against their own pipelines
        // before recording anything that needs it.
        if (!m_overlayStencilProbed)
        {
            m_overlayStencilFormat = StencilFormatProbe.PickStencilFormat(m_device);
            m_overlayStencilProbed = true;
        }

        // A camera that blends encoded has its overlays drawn through the target's UNORM twin,
        // as its post tonemap pass is.
        bool encoded = view.Settings.EncodedBlending && TextureFormats.IsSrgb(view.TargetFormat)
            && m_graph.HasAlternateView(colorHandle);
        SceneOverlayView overlayView = new SceneOverlayView
        {
            SceneKey = view.SceneKey,
            ViewProjection = unjitteredViewProj,
            CameraPosition = view.Camera.Position,
            ViewportX = view.ViewportX,
            ViewportY = view.ViewportY,
            ViewportWidth = view.ViewportWidth,
            ViewportHeight = view.ViewportHeight,
            TargetWidth = view.Width,
            TargetHeight = view.Height,
            TargetFormat = encoded ? TextureFormats.SrgbTwin(view.TargetFormat) : view.TargetFormat,
            EncodedTarget = encoded,
            DepthStencilFormat = m_overlayStencilFormat,
            FrameIndex = m_frameIndex,
        };

        RGHandle depthStencil = RGHandle.Invalid;
        if (m_overlayStencilFormat != TextureFormat.Undefined)
        {
            depthStencil = m_graph.CreateTransient("scene.overlay.ds",
                new RGTextureDesc(m_overlayStencilFormat, view.Width, view.Height));
        }

        IReadOnlyList<ISceneOverlay> overlays = m_sceneOverlays;

        // The step before the pass, on the frame's encoder: a source's offscreen layers (the GUI's
        // filters and blurs) are drawn there, since passes do not nest.
        PassHandle prepare = m_graph.AddCopyPass("scene.overlay.prepare", builder =>
        {
            _ = builder.NeverCull();
            _ = builder.SetCopyExecute(encoder =>
            {
                foreach (ISceneOverlay overlay in overlays)
                {
                    overlay.PrepareOverlay(encoder, overlayView);
                }
            });
        });

        _ = m_graph.AddRenderPass("scene.overlay", builder =>
        {
            _ = builder.DependsOn(prepare);
            _ = builder.SetColorTarget(0, colorHandle, LoadOp.Load, StoreOp.Store,
                ClearColor.Black, alternateView: encoded);
            if (depthStencil.IsValid)
            {
                // The depth goes unused; the stencil clears to nought for the fills.
                _ = builder.SetDepthTarget(depthStencil, LoadOp.Clear, StoreOp.DontCare,
                    Depth.ClearValue, default, LoadOp.Clear, StoreOp.DontCare, 0);
            }

            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                foreach (ISceneOverlay overlay in overlays)
                {
                    overlay.Render(encoder, overlayView);
                }
            });
        });
    }

    /// The debug drawing for one view: the GLOBAL list, this view's SCENE list, and this view's
    /// OWN list, projected by the unjittered matrix into the final image. The scene list draws
    /// in every view of that scene; the view list only here.
    ///
    /// The two per view lists are cast from the OBJECTS the view carries, where the Beef cast
    /// from `void*`: a C# reference needs no unsafe cast, and a wrong one answers null rather
    /// than reading another type's bytes.
    private void DeclareViewDebugDraw(RenderView view, uint viewIndex, RGHandle colorHandle,
        RGHandle overlayDepth, Float4x4 unjitteredViewProj)
    {
        if (m_debugPass == null)
        {
            return;
        }

        DebugDraw? sceneDebug = view.DebugScene as DebugDraw;
        DebugDraw? viewDebug = view.DebugViewList as DebugDraw;
        if ((m_debugGlobal == null) && (sceneDebug == null) && (viewDebug == null))
        {
            return;
        }

        m_debugPass.DeclareGeometry(m_graph, colorHandle, overlayDepth, unjitteredViewProj,
            m_debugGlobal, sceneDebug, viewDebug, view.TargetFormat, m_pass.DepthFormat,
            view.ViewportX, view.ViewportY, view.ViewportWidth, view.ViewportHeight,
            m_frameIndex, viewIndex);

        m_debugPass.DeclareScreen(m_graph, colorHandle, unjitteredViewProj, m_debugGlobal,
            sceneDebug, viewDebug, view.TargetFormat, view.ViewportX, view.ViewportY,
            view.ViewportWidth, view.ViewportHeight, m_frameIndex, viewIndex);
    }
}
