namespace Diligent.Scenes.Resource;

/// Which instance an entity belongs to, and where in its member list.
///
/// The state is BORROWED from the scene: valid until the instance is torn down, which is
/// exactly as long as the question was worth asking.
public struct PrefabMemberInfo
{
    public PrefabInstanceState? State;
    public int MemberIndex;

    public PrefabMemberInfo(PrefabInstanceState? state, int memberIndex)
    {
        State = state;
        MemberIndex = memberIndex;
    }
}
