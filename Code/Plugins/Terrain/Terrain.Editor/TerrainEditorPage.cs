using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Resource;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Graphics;
using Diligent.Shell;
using static Diligent.Core.Math;

namespace Terrain;

/// A terrain on the GUI from the preview pages' markup (Data/Editor/PreviewPage.xml). The cooked
/// terrain on a preview lit by a sun (its self-shadowing shown), beside its rows. The asset keeps
/// its layers in parallel lists, so the rows are the page's own, not its reflection's: under
/// Terrain the heightfield and the splat weights it is painted with, whether it casts shadows,
/// how soft the height blend is and the size every layer's textures are packed at; under Base
/// layer what shows wherever no paint covers (its albedo, normal, ORM and height maps and its
/// tiling); under Paint layers a list, each layer a group of its maps (albedo, normal, ORM,
/// height, coverage mask) and its tiling. A layer's place in the list is its channel in the splat
/// weights, so the list adds and removes but does not reorder; a layer removed frees its weights
/// and moves those above it down. A terrain with no splat weights gets new ones from the bar's
/// New Splat Weights (the paint tool only edits weights that exist). What the cooked terrain is
/// (its grid, world size, chunks) are read-only rows.
///
/// Each edit is one undo step (the whole asset before and after: it is small). Save writes it and
/// asks for a cook, after which the preview follows the new product. Brushes never live here:
/// sculpting and painting are the scene view's tools.
public sealed class TerrainEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/PreviewPage.xml";

    /// The sizes New Splat Weights offers, in its menu's order.
    public static readonly int[] SplatSizes = [512, 1024, 2048];

    private static readonly LayerMap[] LayerMaps =
    [
        new LayerMap("albedo", "Albedo", "Its colour", null),
        new LayerMap("normal", "Normal", "Its normal map (none: flat)", PaletteMap.Normal),
        new LayerMap("orm", "ORM",
            "Its occlusion, roughness and metalness (none: 1, 1, 0)", PaletteMap.Orm),
        new LayerMap("height", "Height",
            "Its height map, which the height blend reads where layers meet (none: flat)",
            PaletteMap.Height),
        new LayerMap("mask", "Coverage",
            "A mask of where it may show over what it is painted on (none: everywhere)",
            PaletteMap.Mask),
    ];

    /// The base layer's maps.
    private static readonly (string Path, string Shown, string About)[] BaseMaps =
    [
        ("albedo", "Albedo", "Its colour (none: white)"),
        ("normal", "Normal", "Its normal map (none: flat)"),
        ("orm", "ORM", "Its occlusion, roughness and metalness (none: 1, 1, 0)"),
        ("height", "Height", "Its height map, which the height blend reads (none: flat)"),
    ];

    private readonly PreviewPane? m_pane;
    private readonly ToolMenuButton? m_splat;

    private PropertyBag? m_terrainRows;
    private PropertyBag? m_baseRows;
    private PropertyBag? m_layerRows;

    /// The preview terrain entity, BY ITS ID: a code reload restores the preview scene by
    /// rebuilding its entities, which keeps their ids and not their handles.
    private Guid m_entityId;

    /// Its handle now, found by its id; invalid while there is none.
    private EntityHandle PreviewTerrain =>
        PreviewScene?.FindEntity(m_entityId) ?? EntityHandle.Invalid;

    /// The cooked terrain, retained; follows reloads.
    private Proxy<TerrainResource> m_product;

    /// What the preview and the facts show.
    private TerrainResource? m_shownProduct;

    /// It takes `services`.
    public TerrainEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(TerrainAsset), MarkupPath)
    {
        // Its layers live in parallel lists no one edits by hand: the rows are the page's own. An
        // older terrain's shorter lists are squared by its first edit, not by opening it.
        HideAssetRows();
        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "terrain.preview")
            {
                OnFrame = FramePreview,
            };

            BuildPreviewScene();
            m_splat = AddSplatButton();
        }

        BuildRows();
        if (Context.Resources != null)
        {
            m_product = Context.Resources.Bind<TerrainResource>(InstanceId);
            m_product.Retain();
        }

        ShowRows();
        ShowFacts();
    }

    /// The rows' sections: the terrain's, its base layer's, its paint layers'.
    public PropertyBag? TerrainRows => m_terrainRows;

    public PropertyBag? BaseRows => m_baseRows;

    public PropertyBag? LayerRows => m_layerRows;

    // === For tests ===

    public TerrainAsset? Asset => ObjectAs<TerrainAsset>();

    public ToolMenuButton? SplatButton => m_splat;

    public PreviewPane? Pane => m_pane;

    /// Writes `value` to row `path` of `rows` as the grid commits an edit (one undo step).
    public void EditRow(PropertyBag rows, string path, Variant value)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // As the grid's commit leaves it.
        rows.SetValue(path, 0, value);
        Committed(rows, path, value);
    }

    /// A list edit of the paint layers as the grid makes one (an add, a remove).
    public void EditLayers(ListEdit edit)
    {
        TerrainAsset? asset = Asset;
        if (asset == null)
        {
            return;
        }

        if (edit.Kind == ListEdit.ListOp.Insert)
        {
            // At the end, its maps unset: the next channel of the weights.
            EditWhole("edit_terrain", edited =>
            {
                TerrainAsset terrainAsset = (TerrainAsset)edited;
                TerrainAssetEdit.Square(terrainAsset);
                TerrainAssetEdit.AddLayer(terrainAsset);
            });
        }
        else if ((edit.Kind == ListEdit.ListOp.Remove) && (edit.Index >= 0)
            && (edit.Index < asset.PaletteAlbedoIds.Count))
        {
            int index = edit.Index;

            // Its weights freed and those above it moved down, in the live weights and their
            // files.
            RemapWeightsOnRemove((uint)index);
            EditWhole("edit_terrain", edited =>
            {
                TerrainAsset terrainAsset = (TerrainAsset)edited;
                TerrainAssetEdit.Square(terrainAsset);
                _ = TerrainAssetEdit.RemoveLayer(terrainAsset, index);
            });
        }

        // The list as the terrain holds it (a move, which the list does not offer, goes back).
        ShowRows();
    }

    /// New splat weights of `size` texels a side, made beside the terrain and given to it (one
    /// undo step for the terrain; the new asset stays). False when it has some already.
    public bool CreateSplatWeights(int size)
    {
        // Made here, not by a stroke: the paint tool edits weights that exist, so no stroke ever
        // makes an asset and its undo stays the stroke's.
        TerrainAsset? asset = Asset;
        if ((asset == null) || (asset.WeightsId != Guid.Empty) || (Context.Project == null))
        {
            return false;
        }

        // Beside the terrain, in its group.
        Instance? self = Context.Project.SourceDb.GetInstance(InstanceId);
        Group? group = self?.OwningGroup ?? Context.Project.SourceDb.RootGroup;
        if (group == null)
        {
            return false;
        }

        // A free name: CreateInstance hands back whatever holds a taken one, and the starter
        // written below would overwrite it (weights an undo left, or another asset of that name).
        string name = group.UniqueInstanceName($"{Title}_splat");
        Instance? made = group.CreateInstance(name, typeof(SplatmapAsset).FullName!);
        if (made == null)
        {
            Context.Notify(NoticeKind.Error,
                $"No splat weights made: '{name}' could not be created.");
            return false;
        }

        SplatmapAsset splat = new SplatmapAsset
        {
            Width = (size > 0) ? size : 1024,
        };

        splat.Height = splat.Width;

        // All zero: the base layer everywhere, as its cook makes it.
        _ = made.WriteObject(splat);
        Guid id = made.Id;
        EditWhole("edit_terrain", edited => ((TerrainAsset)edited).WeightsId = id);
        Context.RequestCook(false);
        Context.Notify(NoticeKind.Success, $"Made splat weights '{name}'.");
        return true;
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        m_pane?.Update(dt);

        // The cooked terrain came, or a cook replaced it: the preview, its framing and the facts
        // follow.
        TerrainResource? product = m_product.Get;
        if (product != m_shownProduct)
        {
            bool first = m_shownProduct == null;
            m_shownProduct = product;
            PointPreviewAt(product);
            if (first)
            {
                FramePreview();
            }

            ShowFacts();
        }
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose() => m_pane?.Close();

    public override void Detach()
    {
        PointPreviewAt(null);
        m_product.Forget();

        // The grid's sections let go of the rows before they go.
        ClearSections();
        base.Detach();
    }

    // The restore gave the preview entity back without the product the page set on it directly.
    public override void OnScenesRestored() => PointPreviewAt(m_product.Get);

    protected override void OnObjectChanged()
    {
        ShowRows();
        PointPreviewAt(m_product.Get);
    }

    // === The rows ===

    private static PropertyInfo AddReference(PropertyBag rows, string path, string shown,
        string about, Type type)
    {
        PropertyInfo info = rows.Add(path, PropertyKind.Reference, new Variant(string.Empty));
        info.DisplayName = shown;
        info.Description = about;
        info.ReferenceType = type;
        return info;
    }

    private static void Tile(PropertyInfo? info, string about)
    {
        if (info == null)
        {
            return;
        }

        info.DisplayName = "Tile";
        info.Description = about;
        info.HasRange = true;
        info.Min = 0.1;
        info.Max = 8192.0;
        info.Step = 1.0;
    }

    private static Guid LayerMapId(TerrainAsset asset, LayerMap map, int index)
    {
        if (map.Map.HasValue)
        {
            return TerrainAssetEdit.MapId(asset, map.Map.Value, index);
        }

        return (index < asset.PaletteAlbedoIds.Count) ? asset.PaletteAlbedoIds[index] : Guid.Empty;
    }

    /// The layer a path names ("layers.2.normal": 2), or -1.
    private static int LayerOf(string path)
    {
        string element = Toolkit.ParentPropertyPath(path).ToString();
        if (!Toolkit.ParentPropertyPath(element).SequenceEqual("layers"))
        {
            return -1;
        }

        return int.TryParse(LastSegment(element), CultureInfo.InvariantCulture, out int index)
            && (index >= 0)
                ? index
                : -1;
    }

    private static string LastSegment(string path)
    {
        int dot = path.LastIndexOf('.');
        return (dot >= 0) ? path[(dot + 1)..] : path;
    }

    /// The id as a row shows it: empty for none.
    private static string GuidText(Guid id) => (id != Guid.Empty) ? id.ToString() : string.Empty;

    private static Guid GuidOf(string text)
    {
        string trimmed = text.Trim();
        return ((trimmed.Length != 0) && Guid.TryParse(trimmed, out Guid id))
            ? id
            : Guid.Empty;
    }

    private void BuildRows()
    {
        m_terrainRows = new PropertyBag();
        m_baseRows = new PropertyBag();
        m_layerRows = new PropertyBag();

        _ = AddReference(m_terrainRows, "heightfield", "Heightfield",
            "The heights it is drawn from (shared with its collision and navigation)",
            typeof(Diligent.Heightfield.Heightfield));
        _ = AddReference(m_terrainRows, "weights", "Splat weights",
            "Where each paint layer shows, as the Paint Layers tool paints it (none: the base "
            + "layer everywhere)", typeof(SplatWeights));
        PropertyInfo shadows = m_terrainRows.Add("castShadows", PropertyKind.Bool,
            new Variant(true));
        shadows.DisplayName = "Casts shadows";
        PropertyInfo blend = m_terrainRows.Add("heightBlend", PropertyKind.Float,
            new Variant(0.25));
        blend.DisplayName = "Height blend";
        blend.Description = "How wide the seam is where layers with height maps meet: smaller "
            + "is crisper";
        blend.HasRange = true;
        blend.Min = 0.0;
        blend.Max = 1.0;
        blend.Step = 0.01;
        blend.Hint = "slider";
        PropertyInfo packed = m_terrainRows.Add("textureSize", PropertyKind.Integer,
            new Variant((long)1024));
        packed.DisplayName = "Layer texture size";
        packed.Description = "The size every paint layer's maps are packed at, in texels a side";
        packed.HasRange = true;
        packed.Min = 64.0;
        packed.Max = 4096.0;
        packed.Step = 64.0;

        foreach ((string path, string shown, string about) in BaseMaps)
        {
            _ = AddReference(m_baseRows, path, shown, about,
                typeof(Diligent.Textures.Resource.Texture));
        }

        Tile(m_baseRows.Add("tile", PropertyKind.Float, new Variant(1.0)),
            "How many metres its textures repeat over");

        // The layers as every page's lists: the count with Add, each a group of its maps and its
        // tiling. A layer's place is its channel in the splat weights: added and removed, never
        // moved.
        PropertyInfo list = m_layerRows.AddList("layers", PropertyKind.Group, new Variant());
        list.DisplayName = "Paint layers";
        list.Description = "What the splat weights paint over the base layer, each in its own "
            + "channel";
        list.ListOps = Toolkit.PropertyListAdd | Toolkit.PropertyListRemove;
        foreach (LayerMap map in LayerMaps)
        {
            PropertyInfo? field = m_layerRows.AddElementField("layers", map.Path,
                PropertyKind.Reference, new Variant(string.Empty));
            if (field != null)
            {
                field.DisplayName = map.Shown;
                field.Description = map.About;
                field.ReferenceType = typeof(Diligent.Textures.Resource.Texture);
            }
        }

        Tile(m_layerRows.AddElementField("layers", "tile", PropertyKind.Float,
            new Variant((double)TerrainAssetEdit.NewLayerTileScale)),
            "How many metres its textures repeat over");

        foreach (PropertyBag rows in (PropertyBag[])[m_terrainRows, m_baseRows, m_layerRows])
        {
            rows.SetOnCommit(commit =>
            {
                if (commit.After.Count > 0)
                {
                    Committed(rows, commit.Path, commit.After[0]);
                }
            });

            // Add told the grid before the rows' names were set.
            rows.PropertiesChanged();
        }

        m_layerRows.SetOnListEdited((path, edit) => EditLayers(edit));

        // Each layer by its channel, numbered from 1 as the paint tool's keys are, and closed, by
        // the albedo it shows.
        m_layerRows.SetOnDescribe(DescribeLayer);
        AddSection("terrain", "Terrain", m_terrainRows);
        AddSection("base", "Base layer", m_baseRows);
        AddSection("layers", "Paint layers", m_layerRows);
    }

    private void DescribeLayer(string path, PropertyInfo info)
    {
        if (!Toolkit.ParentPropertyPath(path).SequenceEqual("layers"))
        {
            return;
        }

        if (!int.TryParse(LastSegment(path), CultureInfo.InvariantCulture, out int index))
        {
            return;
        }

        info.DisplayName = $"Layer {index + 1}";
        Guid albedo = GuidOf(m_layerRows!.GetValue($"{path}.albedo", 0).AsString);
        Instance? named = (albedo != Guid.Empty)
            ? Context.Project?.SourceDb.GetInstance(albedo)
            : null;
        info.Summary = (named != null) ? named.Name : "No albedo";
    }

    private void ShowRows()
    {
        TerrainAsset? asset = Asset;
        if ((asset == null) || (m_terrainRows == null) || (m_baseRows == null)
            || (m_layerRows == null))
        {
            return;
        }

        m_terrainRows.SetValue("heightfield", 0, new Variant(GuidText(asset.HeightfieldId)));
        m_terrainRows.SetValue("weights", 0, new Variant(GuidText(asset.WeightsId)));
        m_terrainRows.SetValue("castShadows", 0, new Variant(asset.CastShadows));
        m_terrainRows.SetValue("heightBlend", 0, new Variant((double)asset.HeightBlendContrast));
        m_terrainRows.SetValue("textureSize", 0, new Variant((long)asset.PaletteTextureSize));
        m_baseRows.SetValue("albedo", 0, new Variant(GuidText(asset.BaseAlbedoId)));
        m_baseRows.SetValue("normal", 0, new Variant(GuidText(asset.BaseNormalId)));
        m_baseRows.SetValue("orm", 0, new Variant(GuidText(asset.BaseOrmId)));
        m_baseRows.SetValue("height", 0, new Variant(GuidText(asset.BaseHeightId)));
        m_baseRows.SetValue("tile", 0, new Variant((double)asset.BaseTileScale));

        int layers = asset.PaletteAlbedoIds.Count;
        m_layerRows.ResizeList("layers", 0, layers);
        for (int i = 0; i < layers; i++)
        {
            foreach (LayerMap map in LayerMaps)
            {
                m_layerRows.SetValue($"layers.{i}.{map.Path}", 0,
                    new Variant(GuidText(LayerMapId(asset, map, i))));
            }

            float tile = (i < asset.PaletteTileScales.Count)
                ? asset.PaletteTileScales[i]
                : TerrainAssetEdit.NewLayerTileScale;
            m_layerRows.SetValue($"layers.{i}.tile", 0, new Variant((double)tile));
        }

        SetNotice("heightfield", (asset.HeightfieldId == Guid.Empty)
            ? "This terrain has no heightfield: pick one, or there is nothing to draw."
            : string.Empty);
        if (m_splat != null)
        {
            m_splat.Enabled = asset.WeightsId == Guid.Empty;
        }
    }

    private void ShowFacts()
    {
        TerrainResource? product = m_product.Get;
        if (product == null)
        {
            SetFact("Grid", "Not cooked yet: Save to cook it");
            return;
        }

        List<TerrainFact> facts = [];
        TerrainFact.Of(product, facts);
        foreach (TerrainFact fact in facts)
        {
            SetFact(fact.Name, fact.Value);
        }
    }

    private ToolMenuButton? AddSplatButton()
    {
        // After the bar's own separator, as every page's own controls.
        Node? own = Find<Node>("page-own");
        Node? bar = own?.Parent;
        if ((bar == null) || LoadFailed)
        {
            return null;
        }

        ToolMenuButton splat = new ToolMenuButton
        {
            Id = "terrain-new-weights",
            Text = "New Splat Weights",
            Tooltip = "Make splat weights for this terrain to paint its layers on, at a size "
                + "(texels a side)",
        };

        foreach (int size in SplatSizes)
        {
            _ = splat.Menu.AddItem($"{size} x {size}", () => CreateSplatWeights(size));
        }

        bar.AddChildAt(splat, bar.GetChildIndex(own!) + 1);
        return splat;
    }

    private void Committed(PropertyBag rows, string path, Variant value)
    {
        if (Asset == null)
        {
            return;
        }

        if (rows == m_terrainRows)
        {
            CommittedTerrain(path, value);
            return;
        }

        if (rows == m_baseRows)
        {
            CommittedBase(path, value);
            return;
        }

        int layer = LayerOf(path);
        if ((layer < 0) || (layer >= Asset.PaletteAlbedoIds.Count))
        {
            return;
        }

        string field = LastSegment(path);
        if (field == "tile")
        {
            float tile = (float)System.Math.Max(0.1, value.AsFloat);
            EditWhole("edit_terrain", edited =>
            {
                TerrainAsset terrainAsset = (TerrainAsset)edited;
                TerrainAssetEdit.Square(terrainAsset);
                terrainAsset.PaletteTileScales[layer] = tile;
            });
            return;
        }

        foreach (LayerMap map in LayerMaps)
        {
            if (field != map.Path)
            {
                continue;
            }

            Guid id = GuidOf(value.AsString);
            PaletteMap? kind = map.Map;
            EditWhole("edit_terrain", edited =>
            {
                TerrainAsset terrainAsset = (TerrainAsset)edited;
                TerrainAssetEdit.Square(terrainAsset);
                if (kind.HasValue)
                {
                    TerrainAssetEdit.MapIds(terrainAsset, kind.Value)[layer] = id;
                }
                else
                {
                    terrainAsset.PaletteAlbedoIds[layer] = id;
                }
            });
        }
    }

    private void CommittedTerrain(string path, Variant value)
    {
        if ((path == "heightfield") || (path == "weights"))
        {
            Guid id = GuidOf(value.AsString);
            bool heightfield = path == "heightfield";
            EditWhole("edit_terrain", edited =>
            {
                if (heightfield)
                {
                    ((TerrainAsset)edited).HeightfieldId = id;
                }
                else
                {
                    ((TerrainAsset)edited).WeightsId = id;
                }
            });
        }
        else if (path == "castShadows")
        {
            bool casts = value.AsBool;
            EditWhole("edit_terrain", edited => ((TerrainAsset)edited).CastShadows = casts);
        }
        else if (path == "heightBlend")
        {
            float blend = (float)System.Math.Clamp(value.AsFloat, 0.0, 1.0);
            EditWhole("edit_terrain",
                edited => ((TerrainAsset)edited).HeightBlendContrast = blend);
        }
        else if (path == "textureSize")
        {
            int size = (int)System.Math.Clamp(value.AsInt, 64, 4096);
            EditWhole("edit_terrain",
                edited => ((TerrainAsset)edited).PaletteTextureSize = size);
        }
    }

    private void CommittedBase(string path, Variant value)
    {
        if (path == "tile")
        {
            float tile = (float)System.Math.Max(0.1, value.AsFloat);
            EditWhole("edit_terrain", edited => ((TerrainAsset)edited).BaseTileScale = tile);
            return;
        }

        Guid id = GuidOf(value.AsString);
        string field = path;
        EditWhole("edit_terrain", edited =>
        {
            TerrainAsset terrainAsset = (TerrainAsset)edited;
            if (field == "albedo")
            {
                terrainAsset.BaseAlbedoId = id;
            }
            else if (field == "normal")
            {
                terrainAsset.BaseNormalId = id;
            }
            else if (field == "orm")
            {
                terrainAsset.BaseOrmId = id;
            }
            else if (field == "height")
            {
                terrainAsset.BaseHeightId = id;
            }
        });
    }

    private void RemapWeightsOnRemove(uint removed)
    {
        TerrainResource? product = m_product.Get;
        SplatWeights? weights = product?.Weights.Get;
        if ((weights == null) || weights.IsEmpty
            || !SplatBrush.RemapOnPaletteRemove(weights, removed))
        {
            // No live weights (not cooked yet): nothing names the layers by channel.
            return;
        }

        Guid id = product!.Weights.Id;
        if (id != Guid.Empty)
        {
            // Written with the next save, as a brush's strokes are.
            Context.RegisterAssetEdit(Commands, id, TerrainPersist.ForSplat(weights, id));
        }
    }

    // === The preview ===

    private Scene? PreviewScene => m_pane?.Viewport?.Scene;

    private void BuildPreviewScene()
    {
        Scene? scene = PreviewScene;
        if (scene == null)
        {
            return;
        }

        if (scene.GetSystem<TerrainComponentManager>() == null)
        {
            TerrainScene.AddTerrainSceneManagers(scene);
        }

        EntityHandle entity = scene.CreateEntity("PreviewTerrain");
        m_entityId = scene.GetEntityId(entity);
        TerrainComponentManager? terrains = scene.GetSystem<TerrainComponentManager>();
        if (terrains != null)
        {
            // Given its terrain once the product resolves.
            _ = terrains.Add(entity);
        }

        EntityHandle sun = scene.CreateEntity("Sun");
        Transform t = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.5f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.9f),
        };

        scene.SetLocalTransform(sun, t);
        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            ref LightComponent light = ref lights.Add(sun);
            light.Type = LightType.Directional;

            // The terrain's own shadows show.
            light.CastsShadows = true;
        }
    }

    private void PointPreviewAt(TerrainResource? product)
    {
        Scene? scene = PreviewScene;
        TerrainComponentManager? terrains = scene?.GetSystem<TerrainComponentManager>();
        if ((terrains == null) || !PreviewTerrain.IsAssigned || !terrains.Has(PreviewTerrain))
        {
            return;
        }

        ref TerrainComponent component = ref terrains.Edit(PreviewTerrain);
        component.Terrain.SetId(Guid.Empty);

        // The cooked product, or none while it is not cooked.
        component.Terrain.SetDirect(product);
        if (m_pane != null)
        {
            if (product != null)
            {
                m_pane.Show();
            }
            else
            {
                m_pane.ShowEmpty(string.Empty, string.Empty);
            }
        }
    }

    private void FramePreview()
    {
        PreviewViewport? preview = m_pane?.Viewport;
        if (preview == null)
        {
            return;
        }

        TerrainResource? product = m_product.Get;
        Diligent.Heightfield.Heightfield? grid = product?.Heightfield.Get;
        Float2 world = (grid != null) ? grid.WorldSize : new Float2(256.0f, 256.0f);
        float middle = (grid != null) ? (0.5f * (grid.MinY + grid.MaxY)) : 0.0f;
        float size = System.Math.Max(world.X, world.Y);

        // From above a corner, far enough that the whole of it is in view (the terrain is centred
        // on its origin), and its far side within the camera's reach.
        Float3 away = Normalized(new Float3(1.0f, 0.85f, 1.0f));
        float distance = size * 1.25f;
        preview.Camera.Position = new Float3(0.0f, middle, 0.0f) + (away * distance);
        preview.Camera.LookAt(new Float3(0.0f, middle, 0.0f));
        preview.Camera.FarZ = System.Math.Max(preview.Camera.FarZ, distance + size);
    }

    /// A layer's maps: the row's name and what it says, and the list that keeps it (albedo, else
    /// a PaletteMap's).
    private readonly struct LayerMap
    {
        public LayerMap(string path, string shown, string about, PaletteMap? map)
        {
            Path = path;
            Shown = shown;
            About = about;
            Map = map;
        }

        public string Path { get; }

        public string Shown { get; }

        public string About { get; }

        /// Null: the albedos.
        public PaletteMap? Map { get; }
    }
}
