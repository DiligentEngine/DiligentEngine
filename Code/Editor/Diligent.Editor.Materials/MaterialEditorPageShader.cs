using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Shaders;
using Diligent.Shaders.Resource;

namespace Diligent.Editor.Materials;

/// The material's shader: a shader asset, or a built-in (PBR, Unlit or Phong) when it has none. A
/// switch is one undoable edit that re-lays the material by the new shader, keeping every value
/// that still fits, and gives it the effect groups the new shader's vertex stage declares (a group
/// gained or dropped is part of that step); the page follows its shader asset when it recooks.
public sealed partial class MaterialEditorPage
{
    /// The shader asset's cooked source (its property table), or null before it has cooked.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the cooked product through the serializable registry.")]
    private ShaderSource? ReadShader(Guid shader)
    {
        if ((Context.Project == null) || (shader == Guid.Empty))
        {
            return null;
        }

        Instance? product = Context.Project.CookedDb.GetInstance(shader);
        return product?.ReadObject() as ShaderSource;
    }

    /// Moves the material onto a shader asset, or back to the built-in PBR (nil).
    private void SwitchShader(Guid shader)
    {
        MaterialAsset? asset = Edited;
        if ((asset == null) || (shader == asset.Source.ShaderId))
        {
            return;
        }

        if (shader == Guid.Empty)
        {
            SwitchToBuiltIn(BuiltinShading.Pbr);
            return;
        }

        ShaderSource? table = ReadShader(shader);
        if (table == null)
        {
            Context.Notify(NoticeKind.Warning, "That shader has not cooked yet: save it (or fix "
                + "its errors), then pick it again");

            // The row shows the shader it still has.
            return;
        }

        ShaderFlags variants = (ShaderFlags)table.VertexVariantMask;
        ApplyEdit("Shader", s =>
        {
            MaterialShaderLayout.SetShader(s, shader, table);
            AdoptEffects(s, variants);
        });
    }

    private void SwitchToBuiltIn(BuiltinShading shading)
    {
        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        MaterialSource current = asset.Source;
        if ((current.ShaderId == Guid.Empty)
            && (current.ShaderName == MaterialPresets.BuiltinShadingOf(shading).ShaderName))
        {
            return;
        }

        ApplyEdit("Shader", s =>
        {
            MaterialShaderLayout.SetBuiltInShader(s, shading);
            AdoptEffects(s, MaterialPresets.BuiltinShadingOf(shading).VertexVariants);
        });
    }

    /// Binds the material's shader asset (its resource registers it for the preview) and re-lays
    /// the material by its current table: on opening, and whenever it recooks. Not an edit: the
    /// material follows its shader, as the cook lays it out.
    private void BindShader()
    {
        m_shader.Forget();
        m_shader = default;
        m_shaderVersion = 0;
        m_shaderTable.Clear();
        m_shaderVertexVariants = ShaderFlags.None;

        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        if (asset.Source.ShaderId == Guid.Empty)
        {
            // A built-in: its effect groups laid on the effects' tables, not an edit, as a shader
            // asset's layout below is.
            List<string> before = [];
            RowLayoutOf(asset.Source, before);
            AdoptEffects(asset.Source, VertexVariantsOf(asset.Source));
            m_rowsDirty |= !SameLayout(before, asset.Source);
            return;
        }

        Guid id = asset.Source.ShaderId;
        if (Context.Resources != null)
        {
            m_shader = Context.Resources.Bind<ShaderResource>(id);
            m_shader.Retain();
            m_shaderVersion = m_shader.Get?.Version ?? 0;
        }

        m_rowsDirty = true;

        ShaderSource? table = ReadShader(id);
        if (table == null)
        {
            const string Uncooked = "its shader has not cooked, its rows are its own until it "
                + "does";
            GlobalLogger.Log(LogLevel.Warning, $"Editor: material '{Title}': {Uncooked}");
            return;
        }

        table.GetProperties(m_shaderTable);
        m_shaderVertexVariants = (ShaderFlags)table.VertexVariantMask;

        MaterialSource laid = new MaterialSource();
        MaterialShaderLayout.LayOut(asset.Source, table, laid);
        MaterialShaderLayout.Assign(asset.Source, laid);
        AdoptEffects(asset.Source, m_shaderVertexVariants);
    }

    /// `source`'s effect groups laid on the effects' tables by what its shader's vertex stage
    /// declares (a group it lacks added at the effect's defaults). Without the shader system (no
    /// host: a test) the groups the source carries stand.
    private void AdoptEffects(MaterialSource source, ShaderFlags vertexVariants)
    {
        if (m_effectSystem == null)
        {
            return;
        }

        source.AdoptDeclaredEffects(m_effectSystem.Effects.All, vertexVariants);
    }

    /// What the source's shader's vertex stage declares: a built-in's, or its shader asset's.
    private ShaderFlags VertexVariantsOf(MaterialSource source)
    {
        if (source.ShaderId != Guid.Empty)
        {
            return m_shaderVertexVariants;
        }

        BuiltinShadingInfo? builtin = MaterialPresets.FindBuiltinShadingByShader(source.ShaderName);
        return builtin.HasValue ? builtin.Value.VertexVariants : ShaderFlags.None;
    }
}
