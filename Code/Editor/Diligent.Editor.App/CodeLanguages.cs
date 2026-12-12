using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.Logging;
using Diligent.GUI;
using Diligent.Xml;
using Diligent.Xml.Serialization;

namespace Diligent.Editor.App;

/// The code editors' languages by id, for the code pages. A language is a data file of
/// Data/Editor/Code, one for the editor and the GUI sandbox alike (the user's choice, 2026-10-26),
/// named by its id and read through the XML serialization the first time a page asks for it (a
/// script asset's language, "hlsl", "css"); so no list of languages is written anywhere, and one
/// added is a file. The editor's application owns one and hands it to the pages with their services.
public sealed class CodeLanguages
{
    /// Where the languages are, under the data root: &lt;id&gt;.xml each.
    public const string Folder = "Editor/Code/";

    private readonly ReadFile m_read;

    private readonly List<Entry> m_entries = [];

    /// `read` gives a file's text by its path under the data root (false: it is not there).
    public CodeLanguages(ReadFile read) => m_read = read;

    /// A file's text by its path under the data root; false when it is not there.
    public delegate bool ReadFile(string path, out string outText);

    /// The language `id` names, read the first time it is asked for and kept (a miss too); null
    /// when it has no file or the file does not read (logged once). The list's: borrowed.
    public CodeLanguage? Find(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        foreach (Entry entry in m_entries)
        {
            if (entry.Id == id)
            {
                return entry.Language;
            }
        }

        Entry made = new Entry { Id = id, Language = Read(id) };
        m_entries.Add(made);
        return made.Language;
    }

    private CodeLanguage? Read(string id)
    {
        string path = string.Create(CultureInfo.InvariantCulture, $"{Folder}{id}.xml");
        if ((m_read == null) || !m_read(path, out string text))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: no code language '{id}' ({path} is not there): its code shows uncoloured");
            return null;
        }

        XmlDocument document = new XmlDocument();
        CodeLanguage language = new CodeLanguage();
        if (document.Parse(text) == XmlResult.Ok)
        {
            XmlSerializer reader = new XmlSerializer(document);

            // Prepares it once read.
            language.Serialize(reader);
            if (reader.IsOk && (language.Contexts.Count > 0))
            {
                return language;
            }
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Editor: the code language {path} does not read: its code shows uncoloured");
        return null;
    }

    private sealed class Entry
    {
        public string Id = string.Empty;

        /// Null: not there, or did not read.
        public CodeLanguage? Language;
    }
}
