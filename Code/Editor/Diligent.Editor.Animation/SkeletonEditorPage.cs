using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Render;
using Diligent.Runtime.Client;
using ItemId = System.UInt64;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Animation;

/// What a skeleton is, as the page's read-only rows say it: its bones, roots and deepest chain.
public struct SkeletonFacts
{
    public int Bones;
    public int Roots;

    /// Bones below its deepest root, along the longest chain.
    public int Depth;

    public static SkeletonFacts Of(Skeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        SkeletonFacts facts = default;
        facts.Bones = skeleton.BoneCount;
        for (int i = 0; i < skeleton.BoneCount; i++)
        {
            Bone? bone = skeleton.GetBone(i);
            if (bone == null)
            {
                continue;
            }

            if (bone.ParentIndex < 0)
            {
                facts.Roots++;
            }

            int depth = 0;
            Bone? walk = bone;
            while ((walk != null) && (walk.ParentIndex >= 0) && (depth < skeleton.BoneCount))
            {
                depth++;
                walk = skeleton.GetBone(walk.ParentIndex);
            }

            facts.Depth = System.Math.Max(facts.Depth, depth);
        }

        return facts;
    }
}

/// A skeleton on the GUI from its markup (Data/Editor/SkeletonPage.xml). A viewer: a skeleton comes
/// from its model's import and nothing here edits it. Its bones are a tree (each under its parent),
/// with a search that keeps a bone whose name holds it and the bones above it, so where it hangs
/// still shows; a bone the user folds stays folded. Beside it the bind pose, drawn from the asset
/// itself (it shows before a cook), the chosen bone drawn apart. The grid has the chosen bone's
/// facts (its name, index, parent, children and bind position, rotation and scale) and the
/// skeleton's (its bones, roots and deepest chain), all read only.
public sealed class SkeletonEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/SkeletonPage.xml";

    private static readonly string[] BoneRowsAfterName =
        ["index", "parent", "children", "position", "rotation", "scale"];

    private readonly TreeModel m_model = new TreeModel();

    /// The bone each tree node stands for, by node id.
    private readonly List<int> m_rows = [];

    private readonly List<BoneTransform> m_bind = [];
    private readonly List<Float4x4> m_world = [];

    /// The rows; the base's sections let go of them first (ClearSections).
    private readonly PropertyBag m_boneRows = new PropertyBag();

    /// Filled from the asset's source.
    private Skeleton m_skeleton = new Skeleton();

    /// The markup's (its tree holds it).
    private readonly TreeView? m_tree;

    private readonly PreviewPane? m_pane;
    private string m_search = string.Empty;
    private int m_chosen = -1;

    /// Choosing from code: not the user's.
    private bool m_showing;
    private bool m_framed;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reads the asset's fields by reflection.")]
    public SkeletonEditorPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(SkeletonAsset), MarkupPath)
    {
        // Its source is its import's: the rows are what it is, read only.
        HideAssetRows();

        m_tree = Find<TreeView>("skeleton-tree");
        if (m_tree != null)
        {
            m_tree.Model = m_model;
            m_tree.SetOnSelectionChanged(index =>
            {
                if (m_showing || !index.IsValid)
                {
                    return;
                }

                int node = (int)index.InternalId;
                if ((node >= 0) && (node < m_rows.Count))
                {
                    ChooseBone(m_rows[node]);
                }
            });
        }

        Find<TextField>("skeleton-search")?.SetOnTextChanging(text => Search(text.ToString()));

        AddFact("name", "Name");
        AddFact("index", "Index");
        AddFact("parent", "Parent");
        AddFact("children", "Children");
        AddFact("position", "Bind position");
        AddFact("rotation", "Bind rotation");
        AddFact("scale", "Bind scale");

        // Add told the grid before the rows' names were set.
        m_boneRows.PropertiesChanged();
        AddSection("bone", "Bone", m_boneRows);

        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "skeleton.preview")
            {
                OnFrame = FramePreview,
            };
        }

        BuildSkeleton();
        ChooseBone((m_skeleton.BoneCount > 0) ? 0 : -1);
    }

    public int ChosenBone => m_chosen;

    // === For tests ===

    public PropertyBag BoneRows => m_boneRows;

    public Skeleton ShownSkeleton => m_skeleton;

    /// A rotation as its row says it: degrees about an axis ("90° about 0, 1, 0"; "None").
    public static string DescribeRotation(Quaternion rotation)
    {
        Quaternion q = rotation;
        float length = System.MathF.Sqrt((q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W));
        if (length < 1e-6f)
        {
            return "None";
        }

        q = new Quaternion(q.X / length, q.Y / length, q.Z / length, q.W / length);

        // The shorter way round (a half turn, w about 0, either way).
        if (q.W < -1e-5f)
        {
            q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
        }

        float angle = 2.0f * System.MathF.Acos(System.Math.Clamp(q.W, -1.0f, 1.0f));
        float degrees = angle * 180.0f / System.MathF.PI;
        float s = System.MathF.Sqrt(System.Math.Max(1.0f - (q.W * q.W), 0.0f));
        if ((degrees < 0.05f) || (s < 1e-5f))
        {
            return "None";
        }

        StringBuilder text = new StringBuilder();
        Short(degrees, text);
        _ = text.Append("° about ");
        Describe(new Float3(q.X / s, q.Y / s, q.Z / s), text);
        return text.ToString();
    }

    /// The bone chosen (-1: none): drawn apart, its facts in the grid, its row selected.
    public void ChooseBone(int bone)
    {
        m_chosen = ((bone >= 0) && (bone < m_skeleton.BoneCount)) ? bone : -1;
        ShowBone();
        if (m_tree == null)
        {
            return;
        }

        m_showing = true;
        for (int node = 0; node < m_rows.Count; node++)
        {
            if (m_rows[node] == m_chosen)
            {
                m_tree.SetSelectedIds([(ItemId)node]);
            }
        }

        m_showing = false;
    }

    /// The tree keeps the bones whose names hold `text` and those above them (empty: all).
    public void Search(string text)
    {
        m_search = (text ?? string.Empty).Trim();
        ShowTree();
    }

    /// The tree's rows, indented ("Hips\n  Spine\n    Chest").
    public string Tree()
    {
        // The rows in the model's order, each indented by its depth among the rows shown.
        StringBuilder text = new StringBuilder();
        foreach (int bone in m_rows)
        {
            int depth = 0;
            for (int walk = ParentOf(bone); walk >= 0; walk = ParentOf(walk))
            {
                depth++;
            }

            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            for (int i = 0; i < depth; i++)
            {
                _ = text.Append("  ");
            }

            _ = text.Append(m_skeleton.GetBone(bone)?.Name ?? string.Empty);
        }

        return text.ToString();
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        if (m_pane == null)
        {
            return;
        }

        PreviewViewport? preview = m_pane.Viewport;
        int count = m_skeleton.BoneCount;
        if (count <= 0)
        {
            m_pane.ShowEmpty("No bones", "This skeleton has none to show.");
        }
        else
        {
            m_pane.Show();
        }

        if ((preview != null) && preview.IsValid && (count > 0))
        {
            DebugDraw draw = preview.SceneDebugDraw;
            draw.DrawGrid(new Float3(0.0f, 0.0f, 0.0f), 4.0f, 8,
                new Color(0.25f, 0.25f, 0.28f, 1.0f));

            while (m_bind.Count > count)
            {
                m_bind.RemoveAt(m_bind.Count - 1);
            }

            while (m_bind.Count < count)
            {
                m_bind.Add(new BoneTransform());
            }

            Span<BoneTransform> bind = CollectionsMarshal.AsSpan(m_bind);
            for (int b = 0; b < count; b++)
            {
                Bone? bone = m_skeleton.GetBone(b);
                bind[b] = (bone != null) ? bone.LocalBindPose : new BoneTransform();
            }

            AnimationPreview.DrawSkeletonBones(draw, m_skeleton, bind, m_world,
                Float4x4.Identity(), m_chosen);
            if (!m_framed)
            {
                m_framed = AnimationPreview.FrameBones(m_pane,
                    CollectionsMarshal.AsSpan(m_world));
            }
        }

        m_pane.Update(dt);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        if (m_tree != null)
        {
            m_tree.Model = null;
        }

        m_pane?.Close();

        // The grid's sections let go of the rows before the page does (the base's outlive these).
        ClearSections();
        base.OnClose();
    }

    protected override void OnObjectChanged()
    {
        // Read again from its source (a page_reload, a re-import): its bones may be others now.
        BuildSkeleton();
        ChooseBone((m_chosen < m_skeleton.BoneCount) ? m_chosen : -1);
    }

    // Three decimals, a trailing zero dropped: what a bind pose's numbers need, and no more.
    private static void Short(float value, StringBuilder outText)
    {
        double rounded = (long)((value * 1000.0) + ((value < 0.0f) ? -0.5 : 0.5)) / 1000.0;
        _ = outText.Append((rounded == 0.0)
            ? "0"
            : rounded.ToString("0.###", CultureInfo.InvariantCulture));
    }

    private static void Describe(Float3 v, StringBuilder outText)
    {
        Short(v.X, outText);
        _ = outText.Append(", ");
        Short(v.Y, outText);
        _ = outText.Append(", ");
        Short(v.Z, outText);
    }

    private static string Describe(Float3 v)
    {
        StringBuilder text = new StringBuilder();
        Describe(v, text);
        return text.ToString();
    }

    private void AddFact(string path, string shown)
    {
        PropertyInfo info = m_boneRows.Add(path, PropertyKind.String, new Variant(string.Empty));
        info.DisplayName = shown;
        info.ReadOnly = true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    private void BuildSkeleton()
    {
        SkeletonAsset? asset = ObjectAs<SkeletonAsset>();
        m_skeleton = new Skeleton();
        asset?.Source.FillSkeleton(m_skeleton);
        m_framed = false;
        ShowTree();
        ShowFacts();
    }

    private void ShowFacts()
    {
        SkeletonFacts facts = SkeletonFacts.Of(m_skeleton);
        SetFact("Bones", facts.Bones.ToString(CultureInfo.InvariantCulture));
        SetFact("Roots", facts.Roots.ToString(CultureInfo.InvariantCulture));
        SetFact("Deepest chain", string.Create(CultureInfo.InvariantCulture,
            $"{facts.Depth} below its root"));
    }

    private void ShowTree()
    {
        m_showing = true;

        // A bone the user folded stays folded through the rebuild (a search, a reload).
        List<int> folded = [];
        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                if (!m_tree.IsIdExpanded((ItemId)node))
                {
                    folded.Add(m_rows[node]);
                }
            }
        }

        // A search keeps the bones whose names hold it, and every bone above one (where it hangs).
        AnimationPreview.FillBoneTree(m_model, m_rows, m_skeleton, m_search);

        int chosen = -1;
        for (int node = 0; node < m_rows.Count; node++)
        {
            if (m_rows[node] == m_chosen)
            {
                chosen = node;
            }
        }

        if (m_tree != null)
        {
            for (int node = 0; node < m_rows.Count; node++)
            {
                // A search opens what it found.
                m_tree.SetIdExpanded((ItemId)node,
                    !folded.Contains(m_rows[node]) || (m_search.Length != 0));
            }

            if (chosen >= 0)
            {
                m_tree.SetSelectedIds([(ItemId)chosen]);
            }
        }

        m_showing = false;
    }

    private void ShowBone()
    {
        Bone? bone = (m_chosen >= 0) ? m_skeleton.GetBone(m_chosen) : null;
        if (bone == null)
        {
            SetRow("name", "None chosen");
            foreach (string path in BoneRowsAfterName)
            {
                SetRow(path, string.Empty);
            }

            return;
        }

        Bone? parent = (bone.ParentIndex >= 0) ? m_skeleton.GetBone(bone.ParentIndex) : null;
        int children = 0;
        for (int b = 0; b < m_skeleton.BoneCount; b++)
        {
            if (ParentOf(b) == m_chosen)
            {
                children++;
            }
        }

        SetRow("name", bone.Name);
        SetRow("index", m_chosen.ToString(CultureInfo.InvariantCulture));
        SetRow("parent", (parent != null) ? parent.Name : "None: a root");
        SetRow("children", children.ToString(CultureInfo.InvariantCulture));
        SetRow("position", Describe(bone.LocalBindPose.Position));
        SetRow("rotation", DescribeRotation(bone.LocalBindPose.Rotation));
        SetRow("scale", Describe(bone.LocalBindPose.Scale));
    }

    private void SetRow(string path, string value)
    {
        if (m_boneRows.GetValue(path, 0).AsString != value)
        {
            m_boneRows.SetValue(path, 0, new Variant(value));
        }
    }

    private int ParentOf(int bone) => m_skeleton.GetBone(bone)?.ParentIndex ?? -1;

    // === The preview ===

    private void FramePreview()
    {
        if (m_pane != null)
        {
            _ = AnimationPreview.FrameBones(m_pane, CollectionsMarshal.AsSpan(m_world));
        }
    }
}
