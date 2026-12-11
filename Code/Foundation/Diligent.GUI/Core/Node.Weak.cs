using System.Threading;

namespace Diligent.GUI;

// How anything other than the tree holds a node: a slot and a generation in its GUI's element
// table, resolved on every use, reading as gone once the node is destroyed.
//
// THIS SURVIVES THE COLLECTOR, and it is worth saying why, since most of the Beef's reference
// machinery did not. A weak hold here is not about memory: it answers IDENTITY. Element<T> and an
// action's target both need to know whether the node they named is still the node in that slot,
// and a plain C# reference cannot answer that, because holding one would keep a removed node in
// the tree's place for ever rather than reporting it gone. Same mechanism, different question.
//
// TAKESCRIPTWEAK IS NOT HERE, by the no-scripting decision. It returned a ScriptWeakRef, which was
// TakeElementRef's answer re-wrapped into a script type, so nothing is lost but the wrapper.

public partial class Node
{
    private static long s_nextSerial;

    private readonly ulong m_serial = (ulong)Interlocked.Increment(ref s_nextSerial);

    /// The table it took a slot in; null until it takes one.
    private ElementTable? m_elementTable;

    private uint m_elementSlot;

    /// A number no other node of this process has or had, set at construction: an address can be
    /// reused by a later node, this cannot.
    public ulong Serial => m_serial;

    /// This node's place in its GUI's element table, taking a slot the first time. An empty ref,
    /// with a null table, for a node in no GUI.
    public ElementRef TakeElementRef()
    {
        if (m_elementTable == null)
        {
            ElementTable? table = ElementTable;
            if (table == null)
            {
                return new ElementRef();
            }

            m_elementTable = table;
            m_elementSlot = table.Take(this);
        }

        return new ElementRef(
            m_elementTable,
            m_elementSlot,
            m_elementTable.Generation(m_elementSlot));
    }
}
