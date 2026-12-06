using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.Xml;

/// One node in a document tree.
///
/// The Beef said a node OWNS its children, that deleting one deletes the subtree, and that
/// RemoveChild hands that ownership back. The collector owns every node here, so what is left of
/// that is the SHAPE: RemoveChild detaches and the caller keeps the subtree, ClearChildren
/// detaches the lot and lets them go. Nothing is freed by either, and a detached subtree stays
/// usable as long as something refers to it.
///
/// The Beef also noted that no allocator is threaded through the nodes, since Beef allocates
/// through new. The same is true here for the same reason.
public abstract class XmlNode
{
    private readonly XmlNodeType m_nodeType;
    private uint m_line;
    private XmlNode? m_parent;
    private XmlNode? m_firstChild;
    private XmlNode? m_lastChild;
    private XmlNode? m_prevSibling;
    private XmlNode? m_nextSibling;

    protected XmlNode(XmlNodeType nodeType) => m_nodeType = nodeType;

    public XmlNodeType NodeType => m_nodeType;

    /// The line it began on in the text it was parsed from (1-based: an element's "&lt;", an
    /// attribute's name), so what reads a document can say where something is; 0 when it was made
    /// in code.
    public uint Line
    {
        get => m_line;
        set => m_line = value;
    }

    public XmlNode? Parent => m_parent;

    public XmlNode? FirstChild => m_firstChild;

    public XmlNode? LastChild => m_lastChild;

    public XmlNode? PrevSibling => m_prevSibling;

    public XmlNode? NextSibling => m_nextSibling;

    public bool HasChildren => m_firstChild is not null;

    public int ChildCount
    {
        get
        {
            int count = 0;
            for (XmlNode? child = m_firstChild; child is not null; child = child.m_nextSibling)
            {
                count++;
            }

            return count;
        }
    }

    /// The document this node belongs to, or null for a detached subtree.
    public XmlDocument? OwnerDocument
    {
        get
        {
            XmlNode node = this;
            while (node.m_parent is not null)
            {
                node = node.m_parent;
            }

            return node as XmlDocument;
        }
    }

    /// The direct children, in order.
    ///
    /// Beef's XmlNodeChildren was an IEnumerator over the live sibling chain, with the warning
    /// that it must not be held across a change to that chain. C#'s iterator says the same thing
    /// in the language: it walks the chain lazily, and changing the chain under it is the
    /// caller's mistake either way.
    public IEnumerable<XmlNode> Children
    {
        get
        {
            for (XmlNode? child = m_firstChild; child is not null; child = child.m_nextSibling)
            {
                yield return child;
            }
        }
    }

    // ---- tree manipulation ----

    public virtual void AppendChild(XmlNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        RequireDetached(child);

        child.m_parent = this;
        child.m_prevSibling = m_lastChild;
        child.m_nextSibling = null;

        if (m_lastChild is not null)
        {
            m_lastChild.m_nextSibling = child;
        }
        else
        {
            m_firstChild = child;
        }

        m_lastChild = child;
    }

    public void PrependChild(XmlNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        RequireDetached(child);

        child.m_parent = this;
        child.m_prevSibling = null;
        child.m_nextSibling = m_firstChild;

        if (m_firstChild is not null)
        {
            m_firstChild.m_prevSibling = child;
        }
        else
        {
            m_lastChild = child;
        }

        m_firstChild = child;
    }

    /// A null reference node appends, since there is nothing to go before.
    public void InsertBefore(XmlNode newChild, XmlNode? refChild)
    {
        ArgumentNullException.ThrowIfNull(newChild);

        if (refChild is null)
        {
            AppendChild(newChild);
            return;
        }

        RequireChild(refChild);
        RequireDetached(newChild);

        newChild.m_parent = this;
        newChild.m_prevSibling = refChild.m_prevSibling;
        newChild.m_nextSibling = refChild;

        if (refChild.m_prevSibling is not null)
        {
            refChild.m_prevSibling.m_nextSibling = newChild;
        }
        else
        {
            m_firstChild = newChild;
        }

        refChild.m_prevSibling = newChild;
    }

    /// A null reference node prepends, since there is nothing to go after.
    public void InsertAfter(XmlNode newChild, XmlNode? refChild)
    {
        ArgumentNullException.ThrowIfNull(newChild);

        if (refChild is null)
        {
            PrependChild(newChild);
            return;
        }

        RequireChild(refChild);
        RequireDetached(newChild);

        newChild.m_parent = this;
        newChild.m_prevSibling = refChild;
        newChild.m_nextSibling = refChild.m_nextSibling;

        if (refChild.m_nextSibling is not null)
        {
            refChild.m_nextSibling.m_prevSibling = newChild;
        }
        else
        {
            m_lastChild = newChild;
        }

        refChild.m_nextSibling = newChild;
    }

    /// Detaches a child: the caller takes the subtree.
    public void RemoveChild(XmlNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        RequireChild(child);

        if (child.m_prevSibling is not null)
        {
            child.m_prevSibling.m_nextSibling = child.m_nextSibling;
        }
        else
        {
            m_firstChild = child.m_nextSibling;
        }

        if (child.m_nextSibling is not null)
        {
            child.m_nextSibling.m_prevSibling = child.m_prevSibling;
        }
        else
        {
            m_lastChild = child.m_prevSibling;
        }

        child.m_parent = null;
        child.m_prevSibling = null;
        child.m_nextSibling = null;
    }

    public void RemoveFromParent() => m_parent?.RemoveChild(this);

    /// Detaches every child and lets them go, where the Beef deleted them.
    public void ClearChildren()
    {
        XmlNode? child = m_firstChild;
        while (child is not null)
        {
            XmlNode? next = child.m_nextSibling;
            child.m_parent = null;
            child.m_prevSibling = null;
            child.m_nextSibling = null;
            child = next;
        }

        m_firstChild = null;
        m_lastChild = null;
    }

    // ---- content ----

    /// The concatenated text of this node and everything under it, unescaped.
    public abstract void GetInnerText(StringBuilder output);

    /// This node and everything under it, as XML.
    public abstract void GetOuterXml(StringBuilder output);

    /// The two sinks above, as strings, for a caller that wants just the one.
    public string InnerText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            GetInnerText(text);
            return text.ToString();
        }
    }

    public string OuterXml
    {
        get
        {
            StringBuilder text = new StringBuilder();
            GetOuterXml(text);
            return text.ToString();
        }
    }

    /// The Beef asserted these with Debug.Assert, which compiles out of a release build. They
    /// throw here: a node attached in two places leaves a sibling chain that loops or loses its
    /// tail, and finding that later is far worse than being told now. The same reasoning as
    /// Core's FixedList bounds.
    private static void RequireDetached(XmlNode child)
    {
        if (child.m_parent is not null)
        {
            throw new ArgumentException("The node already has a parent.", nameof(child));
        }
    }

    private void RequireChild(XmlNode child)
    {
        if (child.m_parent != this)
        {
            throw new ArgumentException("The node is not a child of this one.", nameof(child));
        }
    }
}
