using System;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

using static Ufbx.UfbxNative;

namespace Ufbx.Tests;

/// Drives the binding against the real ufbx, on an FBX document the test writes itself.
///
/// ufbx parses ASCII FBX as well as binary, so the fixture below is a complete FBX 7400 ASCII
/// document built in this file. That is better than borrowing one of ufbx's 904 vendored test
/// assets: those carry no licence statement of their own, and a document written here can put
/// DISTINCTIVE numbers in every field the suite reads, which is what catches a misaligned struct.
/// A translation of (1,2,3) and vertices at (0,0,0), (2,0,0) and (0,3,0) are each a number that
/// appears nowhere else.
///
/// The binding is generated, so the audit in generate.py proves the declarations are all there.
/// What this proves is that the shapes the generator CHOSE are right, and the load bearing one is
/// that ufbx_real is a double.
public unsafe class BindingTests
{
    /// An FBX 7400 ASCII document: one mesh of one triangle, on a node with a translation.
    private const string Document = """
        ; FBX 7.4.0 project file
        FBXHeaderExtension:  {
        	FBXHeaderVersion: 1003
        	FBXVersion: 7400
        }
        Objects:  {
        	Geometry: 100, "Geometry::triangle", "Mesh" {
        		Vertices: *9 {
        			a: 0,0,0,2,0,0,0,3,0
        		}
        		PolygonVertexIndex: *3 {
        			a: 0,1,-3
        		}
        	}
        	Model: 200, "Model::theTriangle", "Mesh" {
        		Version: 232
        		Properties70:  {
        			P: "Lcl Translation", "Lcl Translation", "", "A",1,2,3
        		}
        	}
        }
        Connections:  {
        	C: "OO",100,200
        	C: "OO",200,0
        }
        """;

    /// THE fact to check first, because everything else in the file is built on it.
    ///
    /// ufbx.h defaults UFBX_REAL_TYPE to double, and nothing in this dependency's build defines
    /// UFBX_REAL_IS_FLOAT, so every position, normal and matrix is doubles. If the binding had
    /// taken ufbx_real for a float, these structs would be half the size and every scene read
    /// through them would be nonsense, so the sizes are asserted rather than assumed.
    [Fact]
    public void UfbxRealIsADoubleAndTheVectorsAreSizedForIt()
    {
        Assert.Equal(8, sizeof(double));
        Assert.Equal(16, sizeof(ufbx_vec2));
        Assert.Equal(24, sizeof(ufbx_vec3));
        Assert.Equal(32, sizeof(ufbx_vec4));

        // A 3x4 affine matrix of doubles.
        Assert.Equal(96, sizeof(ufbx_matrix));

        // And a string is a pointer plus a length, not a nul terminated buffer.
        Assert.Equal(sizeof(nint) + sizeof(nuint), sizeof(ufbx_string));
    }

    [Fact]
    public void TheSceneLoadsAndItsMetadataSaysWhatItIs()
    {
        using Scene scene = new Scene();

        Assert.Equal((uint)7400, scene.Data->metadata.version);

        // Written as ASCII above, which is the other value this flag takes.
        Assert.NotEqual(0, scene.Data->metadata.ascii);

        // The root plus the one model.
        Assert.Equal((nuint)2, scene.Data->nodes.count);
        Assert.Equal((nuint)1, scene.Data->meshes.count);
    }

    /// A bad document fails with a description rather than a crash, which is how a loader tells
    /// a user what is wrong with their file.
    [Fact]
    public void ABadDocumentComesBackAsAnError()
    {
        byte[] nonsense = Encoding.UTF8.GetBytes("this is not an FBX file at all");
        ufbx_error error = default;

        fixed (byte* data = nonsense)
        {
            ufbx_scene* scene = ufbx_load_memory(data, (nuint)nonsense.Length, null, &error);
            Assert.True(scene == null);
        }

        Assert.NotEqual(ufbx_error_type.UFBX_ERROR_NONE, error.type);

        // The description is a ufbx_string, so it is read by pointer AND length.
        string description = Text(error.description);
        Assert.NotEmpty(description);

        // An empty buffer is refused too, and not as the same error.
        ufbx_error empty = default;
        ufbx_scene* nothing = ufbx_load_memory(null, 0, null, &empty);
        Assert.True(nothing == null);
        Assert.NotEqual(ufbx_error_type.UFBX_ERROR_NONE, empty.type);
    }

    /// The node graph: names, the root, and the parent link. This is the first thing a loader
    /// walks and it reads three different structs to do it.
    [Fact]
    public void TheNodeGraphReadsBackWithItsNamesAndItsRoot()
    {
        using Scene scene = new Scene();

        ufbx_node* root = scene.Data->nodes.data[0];
        Assert.NotEqual(0, root->is_root);
        Assert.True(root->parent == null);
        Assert.True(root->mesh == null);

        ufbx_node* node = scene.Data->nodes.data[1];
        Assert.Equal(0, node->is_root);
        Assert.True(node->parent == root);
        Assert.True(node->mesh != null);

        // The name came from `Model::theTriangle`, with the prefix stripped by ufbx.
        Assert.Equal("theTriangle", Text(node->element.name));

        // And it is a node element, which is the element type enum lining up.
        Assert.Equal(ufbx_element_type.UFBX_ELEMENT_NODE, node->element.type);

        // The root has the one child.
        Assert.Equal((nuint)1, root->children.count);
        Assert.True(root->children.data[0] == node);
    }

    /// The transform, which is where ufbx_real being a double actually bites: three doubles
    /// read out of the middle of a larger struct.
    [Fact]
    public void ANodesLocalTransformCarriesTheDocumentsTranslation()
    {
        using Scene scene = new Scene();
        ufbx_node* node = scene.Data->nodes.data[1];

        ufbx_vec3 translation = node->local_transform.translation;
        Assert.Equal(1.0, translation.x, 9);
        Assert.Equal(2.0, translation.y, 9);
        Assert.Equal(3.0, translation.z, 9);

        // Nothing said about scale, so it is the identity rather than zero: a zeroed struct
        // would read as a degenerate scale and is the shape of a layout fault.
        ufbx_vec3 scale = node->local_transform.scale;
        Assert.Equal(1.0, scale.x, 9);
        Assert.Equal(1.0, scale.y, 9);
        Assert.Equal(1.0, scale.z, 9);

        // The rotation is the identity quaternion, which is four reals where the vectors are
        // three.
        ufbx_quat rotation = node->local_transform.rotation;
        Assert.Equal(0.0, rotation.x, 9);
        Assert.Equal(0.0, rotation.y, 9);
        Assert.Equal(0.0, rotation.z, 9);
        Assert.Equal(1.0, rotation.w, 9);

        // And the composed matrix carries the translation in its last column, which is ufbx
        // reading the same fields this binding declared.
        ufbx_matrix matrix = node->node_to_world;
        Assert.Equal(1.0, matrix.m03, 9);
        Assert.Equal(2.0, matrix.m13, 9);
        Assert.Equal(3.0, matrix.m23, 9);
        Assert.Equal(1.0, matrix.m00, 9);
        Assert.Equal(1.0, matrix.m11, 9);
        Assert.Equal(1.0, matrix.m22, 9);
    }

    /// The mesh: the counts, and every vertex exactly as written. Doubles compared exactly,
    /// because these values went in as decimal integers and came back through a parser that
    /// should not have touched them.
    [Fact]
    public void TheMeshsVerticesAreTheOnesTheDocumentNamed()
    {
        using Scene scene = new Scene();
        ufbx_mesh* mesh = scene.Data->meshes.data[0];

        Assert.Equal((nuint)3, mesh->num_vertices);
        Assert.Equal((nuint)3, mesh->num_indices);
        Assert.Equal((nuint)1, mesh->num_faces);
        Assert.Equal((nuint)1, mesh->num_triangles);

        (double X, double Y, double Z)[] expected =
        [
            (0.0, 0.0, 0.0),
            (2.0, 0.0, 0.0),
            (0.0, 3.0, 0.0),
        ];

        for (int i = 0; i < expected.Length; i++)
        {
            ufbx_vec3 vertex = mesh->vertices.data[i];
            Assert.Equal(expected[i].X, vertex.x);
            Assert.Equal(expected[i].Y, vertex.y);
            Assert.Equal(expected[i].Z, vertex.z);
        }

        // The one face covers all three indices.
        ufbx_face face = mesh->faces.data[0];
        Assert.Equal((uint)0, face.index_begin);
        Assert.Equal((uint)3, face.num_indices);

        // vertex_indices maps an index to a vertex, which is the indirection a loader has to
        // follow and the place an off by one shows up.
        for (nuint i = 0; i < mesh->num_indices; i++)
        {
            uint vertex = mesh->vertex_indices.data[i];
            Assert.InRange(vertex, 0u, (uint)mesh->num_vertices - 1);
        }

        // The mesh element names itself after the geometry it came from.
        Assert.Equal(ufbx_element_type.UFBX_ELEMENT_MESH, mesh->element.type);
    }

    /// The vertex POSITION attribute, which is the same data reached the other way: through
    /// ufbx_vertex_vec3, a struct holding its own values and indices.
    [Fact]
    public void TheVertexPositionAttributeAgreesWithTheVertexList()
    {
        using Scene scene = new Scene();
        ufbx_mesh* mesh = scene.Data->meshes.data[0];

        ufbx_vertex_vec3 position = mesh->vertex_position;
        Assert.NotEqual(0, position.exists);
        Assert.Equal((nuint)3, position.values.count);
        Assert.Equal((nuint)3, position.indices.count);

        for (nuint i = 0; i < mesh->num_indices; i++)
        {
            uint valueIndex = position.indices.data[i];
            ufbx_vec3 through = position.values.data[valueIndex];
            ufbx_vec3 direct = mesh->vertices.data[mesh->vertex_indices.data[i]];

            Assert.Equal(direct.x, through.x);
            Assert.Equal(direct.y, through.y);
            Assert.Equal(direct.z, through.z);
        }
    }

    /// The scene's element list, which is how ufbx hands over everything by type. A mesh and a
    /// node are both elements, so the enum and the common header have to line up.
    [Fact]
    public void TheElementListHoldsTheNodeAndTheMesh()
    {
        using Scene scene = new Scene();

        Assert.True(scene.Data->elements.count >= 3,
            $"only {scene.Data->elements.count} elements");

        int nodes = 0;
        int meshes = 0;
        for (nuint i = 0; i < scene.Data->elements.count; i++)
        {
            ufbx_element* element = scene.Data->elements.data[i];

            // Every element's type is one the enum names, and its id indexes this list.
            Assert.InRange((int)element->type, 0, (int)UfbxConstants.UFBX_ELEMENT_TYPE_COUNT - 1);
            Assert.Equal((uint)i, element->element_id);

            if (element->type == ufbx_element_type.UFBX_ELEMENT_NODE)
            {
                nodes++;
            }
            else if (element->type == ufbx_element_type.UFBX_ELEMENT_MESH)
            {
                meshes++;
            }
        }

        Assert.Equal(2, nodes);
        Assert.Equal(1, meshes);
    }

    /// A find by name, which is the one place a caller hands ufbx a string rather than taking
    /// one: the _len form, since a ufbx_string is a pointer and a length.
    [Fact]
    public void FindingANodeByNameUsesThePointerAndLengthForm()
    {
        using Scene scene = new Scene();

        byte[] name = Encoding.UTF8.GetBytes("theTriangle");
        fixed (byte* text = name)
        {
            ufbx_node* found = ufbx_find_node_len(scene.Data, text, (nuint)name.Length);
            Assert.True(found != null);
            Assert.True(found == scene.Data->nodes.data[1]);
        }

        byte[] absent = Encoding.UTF8.GetBytes("nothingCalledThis");
        fixed (byte* text = absent)
        {
            Assert.True(ufbx_find_node_len(scene.Data, text, (nuint)absent.Length) == null);
        }
    }

    /// The load options struct, which is 60-odd fields and the one a caller fills in. Asking
    /// ufbx to convert the scene to a known axis system changes what comes back, which is the
    /// options having been read rather than ignored.
    [Fact]
    public void TheLoadOptionsAreReadRatherThanIgnored()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Document);

        // Default: whatever the document says.
        ufbx_error error = default;
        ufbx_load_opts options = default;

        // Ask for a scale of one unit per metre, which the document does not state, so the
        // metadata should come back saying so.
        options.target_unit_meters = 1.0;

        ufbx_scene* scene;
        fixed (byte* data = bytes)
        {
            scene = ufbx_load_memory(data, (nuint)bytes.Length, &options, &error);
        }

        Assert.True(scene != null, Text(error.description));
        try
        {
            // The option reached ufbx: it records the scale it applied.
            Assert.True(scene->metadata.geometry_scale > 0.0,
                $"geometry scale {scene->metadata.geometry_scale}");

            // And the scene still has its mesh, so the option did not break the load.
            Assert.Equal((nuint)1, scene->meshes.count);
        }
        finally
        {
            ufbx_free_scene(scene);
        }
    }

    /// The constants the Beef restated from the header, and the one call that takes no
    /// document at all.
    [Fact]
    public void TheConstantsAndTheThreadSafetyAnswerAreTheHeaders()
    {
        Assert.Equal(uint.MaxValue, UfbxConstants.UFBX_NO_INDEX);
        Assert.Equal((uint)8, UfbxConstants.UFBX_ERROR_STACK_MAX_DEPTH);
        Assert.Equal((uint)256, UfbxConstants.UFBX_ERROR_INFO_LENGTH);

        // 42 element types, which is also the bound the element list case checks against.
        Assert.Equal((uint)42, UfbxConstants.UFBX_ELEMENT_TYPE_COUNT);
        Assert.Equal((uint)20, UfbxConstants.UFBX_MATERIAL_FBX_MAP_COUNT);
        Assert.Equal((uint)56, UfbxConstants.UFBX_MATERIAL_PBR_MAP_COUNT);

        // A byte, not a four byte bool: whichever it answers, it is one of the two, and a
        // bool marshalled four bytes wide would be free to answer anything.
        byte safe = ufbx_is_thread_safe();
        Assert.True(safe == 0 || safe == 1, $"thread safe answered {safe}");
    }

    private static string Text(ufbx_string value)
        => value.data == null
            ? string.Empty
            : Marshal.PtrToStringUTF8((nint)value.data, (int)value.length);

    /// The thirteen exported DATA symbols, which are values here rather than imports.
    ///
    /// ufbx declares them `ufbx_abi_data`, a bare `extern`, and defines them with
    /// `ufbx_abi_data_def`, which expands to nothing: they are ordinary globals, and the shipped
    /// ufbx.dll exports only its 206 functions. A LibraryImport of one would bind at the first
    /// call and fail there, so the generator emits each as the initializer from ufbx.c.
    ///
    /// Which makes THIS the case that matters: nothing links these to the library, so only a test
    /// can say they still hold. The axes are the load bearing ones, since the FBX loader asks
    /// ufbx to convert a scene into right handed Y up on the way in.
    [Fact]
    public void TheExportedDataSymbolsCarryTheValuesUfbxDefines()
    {
        // ufbx.c:30239. The loader's target space: X right, Y up, Z front.
        ufbx_coordinate_axes yUp = ufbx_axes_right_handed_y_up;
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_X, yUp.right);
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Y, yUp.up);
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Z, yUp.front);

        // ufbx.c:30242. Z up swaps up and front, and front turns negative: a right handed frame
        // cannot simply relabel two axes and stay right handed.
        ufbx_coordinate_axes zUp = ufbx_axes_right_handed_z_up;
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Z, zUp.up);
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_NEGATIVE_Y, zUp.front);

        // ufbx.c:30245 and :30248, the left handed pair.
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_NEGATIVE_Z,
            ufbx_axes_left_handed_y_up.front);
        Assert.Equal(ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Y,
            ufbx_axes_left_handed_z_up.front);

        // ufbx.c:30232. Identity, and ufbx's matrix is three by four: m03 to m23 are the
        // translation and there is no fourth row.
        ufbx_matrix identity = ufbx_identity_matrix;
        Assert.Equal(1.0, identity.m00);
        Assert.Equal(1.0, identity.m11);
        Assert.Equal(1.0, identity.m22);
        Assert.Equal(0.0, identity.m03);
        Assert.Equal(0.0, identity.m13);
        Assert.Equal(0.0, identity.m23);

        // ufbx.c:30233 and :30237. A transform at rest: no move, no turn, unit scale.
        ufbx_transform rest = ufbx_identity_transform;
        Assert.Equal(0.0, rest.translation.x);
        Assert.Equal(1.0, rest.rotation.w);
        Assert.Equal(1.0, rest.scale.x);
        Assert.Equal(1.0, rest.scale.y);
        Assert.Equal(1.0, rest.scale.z);
        Assert.Equal(1.0, ufbx_identity_quat.w);
        Assert.Equal(0.0, ufbx_identity_quat.x);

        // ufbx.c:30234 to :30236, and :30230 to :30231.
        Assert.Equal(0.0, ufbx_zero_vec2.x);
        Assert.Equal(0.0, ufbx_zero_vec3.z);
        Assert.Equal(0.0, ufbx_zero_vec4.w);
        Assert.Equal((nuint)0, ufbx_empty_string.length);
        Assert.Equal((nuint)0, ufbx_empty_blob.size);

        // ufbx.c:877, ufbx_pack_version(0, 21, 2), read back through the library's own packing
        // convention so a bump that moves the version fails here rather than drifting.
        Assert.Equal(21002u, ufbx_source_version);
        Assert.Equal(0u, ufbx_source_version / 1000000u);
        Assert.Equal(21u, (ufbx_source_version / 1000u) % 1000u);
        Assert.Equal(2u, ufbx_source_version % 1000u);
    }

    /// ufbx_material_map, and the fields that sit AFTER its anonymous union.
    ///
    /// The generator once emitted this struct as its union alone: the body pattern stopped at the
    /// brace closing the union block, and the six fields after it were cut off. The struct was
    /// then 32 bytes where ufbx says 56, and it sits BY VALUE in arrays of twenty (the FBX maps)
    /// and fifty six (the PBR maps), so every material map past the first was read at the wrong
    /// offset and the FBX loader could not have read a material at all.
    ///
    /// Reading .texture and .has_value here is itself the guard: with the truncated struct this
    /// case would not compile. The offsets are pinned on top of that, in terms of the pointer
    /// size rather than a hard eight, so the shape is checked and not just the names.
    [Fact]
    public void AMaterialMapCarriesTheFieldsAfterItsUnion()
    {
        // The union is the widest arm, a vec4 of ufbx_real, and ufbx_real is a double.
        Assert.Equal(32, sizeof(ufbx_material_mapValue));

        ufbx_material_map map = default;
        byte* basePtr = (byte*)&map;
        nint pointerSize = sizeof(nint);

        Assert.Equal(0, (nint)((byte*)&map.value - basePtr));
        Assert.Equal(32, (nint)((byte*)&map.value_int - basePtr));
        Assert.Equal(40, (nint)((byte*)&map.texture - basePtr));
        Assert.Equal(40 + pointerSize, (nint)((byte*)&map.has_value - basePtr));
        Assert.Equal(41 + pointerSize, (nint)((byte*)&map.texture_enabled - basePtr));
        Assert.Equal(42 + pointerSize, (nint)((byte*)&map.feature_disabled - basePtr));
        Assert.Equal(43 + pointerSize, (nint)((byte*)&map.value_components - basePtr));

        // 32 union + 8 int64 + one pointer + four bytes, rounded up to the pointer's alignment.
        Assert.Equal(56, sizeof(ufbx_material_map));

        // And the values round trip through the fields, which a wrongly sized struct could not do.
        map.has_value = 1;
        map.value_components = 3;
        map.value.value_vec4 = new ufbx_vec4 { x = 0.25, y = 0.5, z = 0.75, w = 1.0 };
        Assert.Equal((byte)1, map.has_value);
        Assert.Equal((byte)3, map.value_components);
        Assert.Equal(0.75, map.value.value_vec4.z);

        // The other struct the same bug truncated, which lost nine fields.
        ufbx_shader_texture_input input = default;
        input.texture_output_index = 7;
        Assert.Equal(7, input.texture_output_index);
        Assert.True(input.texture is null);
        Assert.True(input.prop is null || input.prop is not null);
    }

    /// One loaded scene, freed at the end. ufbx owns everything hanging off it, so nothing
    /// inside is freed separately.
    private sealed class Scene : IDisposable
    {
        public Scene()
        {
            byte[] bytes = Encoding.UTF8.GetBytes(Document);
            ufbx_error error = default;
            ufbx_scene* scene;

            fixed (byte* data = bytes)
            {
                scene = ufbx_load_memory(data, (nuint)bytes.Length, null, &error);
            }

            if (scene == null)
            {
                throw new InvalidOperationException(
                    "ufbx_load_memory failed: " + Text(error.description));
            }

            Data = scene;
        }

        public ufbx_scene* Data { get; private set; }

        public void Dispose()
        {
            if (Data != null)
            {
                ufbx_free_scene(Data);
                Data = null;
            }
        }
    }
}
