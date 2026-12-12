using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Materials.Resource;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.Textures.Resource;
using MaterialAsset = Diligent.Materials.Pipeline.MaterialAsset;

namespace Diligent.Editor.Materials;

/// The rows, laid out from the material's shader table in three sections: the material's (its
/// shader a reference, the built-in while there is none, the pipeline state), each property its
/// shader declares by its type, and each texture slot; then a section per effect group the material
/// carries. A grid's commit is one undo step.
public sealed partial class MaterialEditorPage
{
    private static readonly string[] BlendItems =
        ["Opaque", "Masked", "AlphaBlend", "Additive", "Multiply", "PremultipliedAlpha"];

    private static readonly string[] DepthItems =
        ["Disabled", "ReadWrite", "ReadOnly", "WriteOnly"];

    private static readonly string[] CullItems = ["None", "Back", "Front"];

    /// A number's parts, by their names in a group.
    private static readonly string[] Parts = ["x", "y", "z", "w"];

    /// The rows made again from the source, under their sections.
    private void BuildRows()
    {
        // The grid lets go of the old rows before they go.
        ClearSections();
        DeleteRows();

        m_materialRows = new PropertyBag();
        m_propertyRows = new PropertyBag();
        m_textureRows = new PropertyBag();

        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        MaterialSource src = asset.Source;

        // The shader: a shader asset, or a built-in (PBR, Unlit or Phong) while it is on none.
        PropertyInfo shaderRow = m_materialRows.Add("shader", PropertyKind.Reference);
        shaderRow.DisplayName = "Shader";
        shaderRow.Description = "A shader asset the material is drawn with; cleared, a built-in";
        shaderRow.ReferenceType = typeof(ShaderResource);

        // The built-ins by their labels, in BuiltinShading's order.
        string[] builtIns = new string[MaterialPresets.BuiltinShadingCount];
        for (int i = 0; i < builtIns.Length; i++)
        {
            builtIns[i] = MaterialPresets.BuiltinShadings[i].Label;
        }

        AddChoiceRow(m_materialRows, "builtIn", "Built-in", builtIns);
        AddChoiceRow(m_materialRows, "blend", "Blend", BlendItems);
        AddChoiceRow(m_materialRows, "depth", "Depth", DepthItems);
        AddChoiceRow(m_materialRows, "cull", "Cull", CullItems);

        // Each value its shader declares, by its type.
        for (int i = 0; (i < src.PropertyNames.Count) && (i < src.PropertyTypes.Count); i++)
        {
            MaterialPropertyRow row =
                MaterialPropertyRows.For((MaterialPropertyType)src.PropertyTypes[i]);
            string name = src.PropertyNames[i];
            if (row == MaterialPropertyRow.None)
            {
                // A sampler has no value to edit (the material system binds it).
                continue;
            }

            if (row == MaterialPropertyRow.Texture)
            {
                // A texture or a render texture (a monitor's screen, a mirror): what makes a
                // Texture, asked of the builders.
                PropertyInfo slot = m_textureRows.Add(name, PropertyKind.Reference);
                slot.ReferenceType = typeof(Texture);
                slot.DisplayName = PropertyNames.Prettify(name);
                continue;
            }

            // A shader asset's property declares its range.
            ShaderProperty? declared = null;
            foreach (ShaderProperty property in m_shaderTable)
            {
                if (property.Name == name)
                {
                    declared = property;
                }
            }

            AddValueRow(m_propertyRows, name, row, declared);

            PropertyInfo? info = m_propertyRows.FindInfo(name);
            if (info == null)
            {
                continue;
            }

            // The standard PBR factors are 0..1 (the normal scale 0..2); any other float a shader
            // gives no range is unbounded.
            bool zeroToOne = (name == "Metallic") || (name == "Roughness")
                || (name == "OcclusionStrength") || (name == "AlphaCutoff");
            if ((row == MaterialPropertyRow.Number) && !info.HasRange
                && (zeroToOne || (name == "NormalScale")))
            {
                info.HasRange = true;
                info.Min = 0.0;
                info.Max = zeroToOne ? 1.0 : 2.0;

                // Over its range.
                info.Hint = "slider";
            }

            info.DisplayName = PropertyNames.Prettify(name);
        }

        // Each effect group the material carries (Wind), a section of its own: its rows from the
        // effect's table, as a custom shader's properties are, with the table's ranges when the
        // page has the shader system serving it; else the group's own layout, unbounded.
        foreach (MaterialEffectGroupSource group in src.Effects)
        {
            PropertyBag rows = new PropertyBag();
            ShaderEffect? table = m_effectSystem?.FindEffect(group.Name);
            for (int i = 0; (i < group.PropertyNames.Count)
                && (i < group.PropertyTypes.Count); i++)
            {
                string name = group.PropertyNames[i];
                MaterialPropertyRow row =
                    MaterialPropertyRows.For((MaterialPropertyType)group.PropertyTypes[i]);
                if ((row == MaterialPropertyRow.None) || (row == MaterialPropertyRow.Texture))
                {
                    // An effect takes uniforms only.
                    continue;
                }

                AddValueRow(rows, name, row, FindEffectProperty(table, name));

                PropertyInfo? info = rows.FindInfo(name);
                if (info != null)
                {
                    info.DisplayName = PropertyNames.Prettify(name);
                }
            }

            m_effectRows.Add(rows);
            m_effectRowNames.Add(group.Name);
        }

        List<PropertyBag> bags = [m_materialRows, m_propertyRows, m_textureRows];
        bags.AddRange(m_effectRows);
        foreach (PropertyBag rows in bags)
        {
            rows.SetOnCommit(commit =>
            {
                if (commit.After.Count > 0)
                {
                    Committed(rows, commit.Path, commit.After[0]);
                }
            });

            // A gesture's previews shown live: written to the source, the preview material built
            // again, no undo step until the commit.
            rows.SetOnPreview(path =>
            {
                Variant value = rows.GetValue(path, 0);
                m_previewing = true;
                bool reshow = m_reshow;
                Committed(rows, path, value);

                // The rows hold the preview already.
                m_reshow = reshow;
                m_previewing = false;
            });

            rows.SetOnCancel(path => CancelGesture());

            // Add told the grid before the rows' names were set.
            rows.PropertiesChanged();
        }

        ShowValues();
        AddSection("material", "Material", m_materialRows);
        AddSection("properties", "Properties", m_propertyRows);
        AddSection("textures", "Textures", m_textureRows);

        // After the shader's own: an effect's values are the material's, not its shader's.
        for (int g = 0; g < m_effectRows.Count; g++)
        {
            AddSection(string.Create(CultureInfo.InvariantCulture,
                $"effect-{m_effectRowNames[g]}"), m_effectRowNames[g], m_effectRows[g]);
        }
    }

    /// The sections' rows let go; the grid let go of them first (ClearSections).
    private void DeleteRows()
    {
        m_materialRows = null;
        m_propertyRows = null;
        m_textureRows = null;
        m_effectRows.Clear();
        m_effectRowNames.Clear();
    }

    /// A value's row by its type, at `path` of `rows`: one way for the shader's properties and an
    /// effect group's parameters. `declared` (the shader's or the effect's) gives its range.
    private static void AddValueRow(PropertyBag rows, string path, MaterialPropertyRow row,
        ShaderProperty? declared)
    {
        bool ranged = (declared != null) && declared.HasRange;
        switch (row)
        {
            case MaterialPropertyRow.Number:
                {
                    PropertyInfo info = rows.Add(path, PropertyKind.Float);
                    if (ranged)
                    {
                        info.HasRange = true;
                        info.Min = declared!.RangeMin;
                        info.Max = declared.RangeMax;

                        // Over its range.
                        info.Hint = "slider";
                    }

                    info.Step = 0.01;
                    break;
                }

            case MaterialPropertyRow.Numbers2:
            case MaterialPropertyRow.Numbers3:
            case MaterialPropertyRow.Numbers4:
                {
                    int count = PartCount(row);
                    PropertyInfo group = rows.Add(path, PropertyKind.Group);
                    group.Hint += string.Create(CultureInfo.InvariantCulture, $"Float{count}");
                    for (int p = 0; p < count; p++)
                    {
                        rows.Add(Toolkit.JoinPropertyPath(path, Parts[p]), PropertyKind.Float)
                            .Step = 0.01;
                    }

                    break;
                }

            case MaterialPropertyRow.Integer:
                {
                    PropertyInfo integer = rows.Add(path, PropertyKind.Integer);
                    if (ranged)
                    {
                        integer.HasRange = true;
                        integer.Min = declared!.RangeMin;
                        integer.Max = declared.RangeMax;
                    }

                    break;
                }

            case MaterialPropertyRow.Color:
                _ = rows.Add(path, PropertyKind.Color);
                break;

            case MaterialPropertyRow.ColorWithIntensity:
                {
                    // A colour that may pass white: its colour as entered, its intensity in w (the
                    // grid's HDR colour, as a field's parts are named).
                    PropertyInfo hdr = rows.Add(path, PropertyKind.Group);
                    hdr.Hint = "ColorHdr";
                    rows.Add(Toolkit.JoinPropertyPath(path, "color"), PropertyKind.Color)
                        .ShowsAlpha = false;

                    PropertyInfo intensity =
                        rows.Add(Toolkit.JoinPropertyPath(path, "intensity"), PropertyKind.Float);
                    intensity.HasRange = true;
                    intensity.Min = 0.0;
                    intensity.Max = 1e6;
                    intensity.Step = 0.05;
                    break;
                }

            default:
                // A texture's row is a slot (BuildRows); a sampler has none.
                break;
        }
    }

    /// Each row's value from the source, where it differs; the preview bar's choices as they are.
    private void ShowValues()
    {
        MaterialAsset? asset = Edited;
        if ((asset == null) || (m_materialRows == null))
        {
            return;
        }

        MaterialSource src = asset.Source;
        Show(m_materialRows, "shader", new Variant(GuidText(src.ShaderId)));

        BuiltinShadingInfo? builtin = MaterialPresets.FindBuiltinShadingByShader(src.ShaderName);
        Show(m_materialRows, "builtIn",
            new Variant((long)(builtin.HasValue ? (int)builtin.Value.Shading : 0)));

        PropertyInfo? builtInRow = m_materialRows.FindInfo("builtIn");
        if ((builtInRow != null) && (builtInRow.Visible != (src.ShaderId == Guid.Empty)))
        {
            // A built-in only while it is on no shader asset.
            builtInRow.Visible = src.ShaderId == Guid.Empty;
            m_materialRows.PropertiesChanged();
        }

        Show(m_materialRows, "blend", new Variant((long)src.BlendMode));
        Show(m_materialRows, "depth", new Variant((long)src.DepthMode));
        Show(m_materialRows, "cull", new Variant((long)src.CullMode));

        for (int i = 0; (i < src.PropertyNames.Count) && (i < src.PropertyTypes.Count); i++)
        {
            string name = src.PropertyNames[i];
            MaterialPropertyRow row =
                MaterialPropertyRows.For((MaterialPropertyType)src.PropertyTypes[i]);
            if (row == MaterialPropertyRow.Texture)
            {
                Show(m_textureRows!, name,
                    new Variant(GuidText(MaterialSourceEdit.TextureFor(src, name))));
            }
            else
            {
                ShowValue(src, m_propertyRows!, name, name, row);
            }
        }

        // Each effect group's values, addressed as `Effect.Property`.
        for (int g = 0; g < m_effectRows.Count; g++)
        {
            foreach (MaterialEffectGroupSource group in src.Effects)
            {
                if (group.Name != m_effectRowNames[g])
                {
                    continue;
                }

                for (int i = 0; (i < group.PropertyNames.Count)
                    && (i < group.PropertyTypes.Count); i++)
                {
                    string name = group.PropertyNames[i];
                    ShowValue(src, m_effectRows[g], name,
                        string.Create(CultureInfo.InvariantCulture, $"{group.Name}.{name}"),
                        MaterialPropertyRows.For((MaterialPropertyType)group.PropertyTypes[i]));
                }
            }
        }

        ShowPreviewChoices();
    }

    /// The value `name` addresses (`Metallic`, `Wind.Strength`) shown in row `path` of `rows`, by
    /// its type.
    private static void ShowValue(MaterialSource src, PropertyBag rows, string path, string name,
        MaterialPropertyRow row)
    {
        switch (row)
        {
            case MaterialPropertyRow.Number:
                Show(rows, path, new Variant((double)MaterialSourceEdit.ReadFloat(src, name)));
                break;

            case MaterialPropertyRow.Numbers2:
            case MaterialPropertyRow.Numbers3:
            case MaterialPropertyRow.Numbers4:
                {
                    int count = PartCount(row);
                    float[] parts = new float[4];
                    _ = MaterialSourceEdit.ReadUniform(src, name,
                        System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                            parts.AsSpan(0, count)));
                    for (int p = 0; p < count; p++)
                    {
                        Show(rows, Toolkit.JoinPropertyPath(path, Parts[p]),
                            new Variant((double)parts[p]));
                    }

                    break;
                }

            case MaterialPropertyRow.Integer:
                {
                    int integer = 0;
                    _ = MaterialSourceEdit.ReadUniform(src, name,
                        System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                            new Span<int>(ref integer)));
                    Show(rows, path, new Variant((long)integer));
                    break;
                }

            case MaterialPropertyRow.Color:
                {
                    Float4 colour = MaterialSourceEdit.ReadFloat4(src, name);
                    Show(rows, path,
                        new Variant(new Color(colour.X, colour.Y, colour.Z, colour.W)));
                    break;
                }

            case MaterialPropertyRow.ColorWithIntensity:
                {
                    Float4 hdr = MaterialSourceEdit.ReadFloat4(src, name);
                    Show(rows, Toolkit.JoinPropertyPath(path, "color"),
                        new Variant(new Color(hdr.X, hdr.Y, hdr.Z, 1.0f)));
                    Show(rows, Toolkit.JoinPropertyPath(path, "intensity"),
                        new Variant((double)hdr.W));
                    break;
                }

            default:
                break;
        }
    }

    /// A grid's commit of `value` to row `path` of `rows`, one undo step (a shader switched,
    /// re-laid by its table).
    private void Committed(PropertyBag rows, string path, Variant value)
    {
        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        // What the edit did, or did not, shown.
        m_reshow = true;
        if (ReferenceEquals(rows, m_materialRows))
        {
            long index = value.AsInt;
            switch (path)
            {
                case "shader":
                    SwitchShader(GuidOf(value.AsString));
                    break;

                case "builtIn":
                    if ((index >= 0) && (index < MaterialPresets.BuiltinShadingCount))
                    {
                        SwitchToBuiltIn((BuiltinShading)index);
                    }

                    break;

                case "blend":
                    ApplyEdit("blend", s => s.BlendMode = (BlendMode)index);
                    break;

                case "depth":
                    ApplyEdit("depth", s => s.DepthMode = (DepthMode)index);
                    break;

                case "cull":
                    ApplyEdit("cull", s => s.CullMode = (CullModeConfig)index);
                    break;

                default:
                    break;
            }

            return;
        }

        if (ReferenceEquals(rows, m_textureRows))
        {
            // Pick, drop and clear are one write: nil removes the slot's binding.
            Guid picked = GuidOf(value.AsString);
            ApplyEdit(path, s => MaterialSourceEdit.SetTexture(s, path, picked));
            return;
        }

        // A value, or one part of it ("Tint.x", "Emissive.intensity").
        string parent = new string(Toolkit.ParentPropertyPath(path));
        string name = (parent.Length == 0) ? path : parent;
        string part = (name.Length == path.Length) ? string.Empty : path[(name.Length + 1)..];
        MaterialSource src = asset.Source;
        if (ReferenceEquals(rows, m_propertyRows))
        {
            MaterialPropertyRow row = MaterialPropertyRow.None;
            for (int i = 0; (i < src.PropertyNames.Count) && (i < src.PropertyTypes.Count); i++)
            {
                if (src.PropertyNames[i] == name)
                {
                    row = MaterialPropertyRows.For((MaterialPropertyType)src.PropertyTypes[i]);
                }
            }

            CommitValue(name, part, row, value);
            return;
        }

        // An effect group's parameter, written as `Effect.Property` into the group's values.
        for (int g = 0; g < m_effectRows.Count; g++)
        {
            if (!ReferenceEquals(rows, m_effectRows[g]))
            {
                continue;
            }

            foreach (MaterialEffectGroupSource group in src.Effects)
            {
                if (group.Name != m_effectRowNames[g])
                {
                    continue;
                }

                for (int i = 0; (i < group.PropertyNames.Count)
                    && (i < group.PropertyTypes.Count); i++)
                {
                    if (group.PropertyNames[i] != name)
                    {
                        continue;
                    }

                    CommitValue(string.Create(CultureInfo.InvariantCulture,
                        $"{group.Name}.{name}"), part,
                        MaterialPropertyRows.For((MaterialPropertyType)group.PropertyTypes[i]),
                        value);
                    return;
                }
            }

            return;
        }
    }

    /// An edit of the value `name` addresses (`Metallic`, `Wind.Strength`), or of its `part`, one
    /// undo step merged per value.
    private void CommitValue(string name, string part, MaterialPropertyRow row, Variant value)
    {
        MaterialAsset? asset = Edited;
        if (asset == null)
        {
            return;
        }

        switch (row)
        {
            case MaterialPropertyRow.Number:
                {
                    float number = (float)value.AsFloat;
                    ApplyEdit(name, s => MaterialSourceEdit.WriteFloat(s, name, number));
                    break;
                }

            case MaterialPropertyRow.Integer:
                {
                    int integer = (int)value.AsInt;
                    ApplyEdit(name, s => MaterialSourceEdit.WriteUniform(s, name,
                        System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                            new Span<int>(ref integer))));
                    break;
                }

            case MaterialPropertyRow.Numbers2:
            case MaterialPropertyRow.Numbers3:
            case MaterialPropertyRow.Numbers4:
                {
                    int count = PartCount(row);
                    int index = PartIndex(part);
                    if ((index >= 0) && (index < count))
                    {
                        float[] parts = new float[4];
                        _ = MaterialSourceEdit.ReadUniform(asset.Source, name,
                            System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                                parts.AsSpan(0, count)));
                        parts[index] = (float)value.AsFloat;
                        ApplyEdit(name, s => MaterialSourceEdit.WriteUniform(s, name,
                            System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                                parts.AsSpan(0, count))));
                    }

                    break;
                }

            case MaterialPropertyRow.Color:
                {
                    Color colour = value.AsColor;
                    ApplyEdit(name, s => MaterialSourceEdit.WriteFloat4(s, name,
                        new Float4(colour.R, colour.G, colour.B, colour.A)));
                    break;
                }

            case MaterialPropertyRow.ColorWithIntensity:
                {
                    Float4 hdr = MaterialSourceEdit.ReadFloat4(asset.Source, name);
                    if (part == "color")
                    {
                        Color picked = value.AsColor;
                        hdr = new Float4(picked.R, picked.G, picked.B, hdr.W);
                    }
                    else if (part == "intensity")
                    {
                        hdr.W = (float)value.AsFloat;
                    }

                    ApplyEdit(name, s => MaterialSourceEdit.WriteFloat4(s, name, hdr));
                    break;
                }

            default:
                break;
        }
    }

    /// An effect's property by name, when the page has the effect's table.
    private static ShaderProperty? FindEffectProperty(ShaderEffect? table, string name)
    {
        if (table == null)
        {
            return null;
        }

        foreach (ShaderProperty property in table.Properties)
        {
            if (property.Name == name)
            {
                return property;
            }
        }

        return null;
    }

    // `value` shown in row `path` of `rows` where it differs.
    private static void Show(PropertyBag rows, string path, Variant value)
    {
        if (rows.FindInfo(path) == null)
        {
            return;
        }

        Variant now = rows.GetValue(path, 0);
        if ((now.Kind != value.Kind) || (now.Compare(value) != 0))
        {
            rows.SetValue(path, 0, value);
        }
    }

    // An enum row named `label`, its choices `items` by their index.
    private static void AddChoiceRow(PropertyBag rows, string path, string label,
        ReadOnlySpan<string> items)
    {
        PropertyInfo info = rows.Add(path, PropertyKind.Enum);
        info.DisplayName = label;
        for (int i = 0; i < items.Length; i++)
        {
            info.AddChoice(items[i], i);
        }
    }

    private static int PartCount(MaterialPropertyRow row) =>
        (row == MaterialPropertyRow.Numbers2) ? 2
            : ((row == MaterialPropertyRow.Numbers3) ? 3 : 4);

    // A number's part by its name in a group (x, y, z, w); -1 when it is none.
    private static int PartIndex(string part)
    {
        for (int i = 0; i < Parts.Length; i++)
        {
            if (part == Parts[i])
            {
                return i;
            }
        }

        return -1;
    }

    // A reference row's text: the guid, empty for none.
    private static string GuidText(Guid id) =>
        (id != Guid.Empty) ? id.ToString() : string.Empty;

    private static Guid GuidOf(string text)
    {
        string trimmed = text.Trim();
        return ((trimmed.Length != 0) && Guid.TryParse(trimmed, out Guid id)) ? id : Guid.Empty;
    }
}
