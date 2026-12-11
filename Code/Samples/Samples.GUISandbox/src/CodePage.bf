using System;
using System.Collections;
using Sedulous.Core;
using Sedulous.GUI;
using Sedulous.Script;

namespace Samples.GUISandbox;

/// WHAT THE PORT HELD BACK OF THE CODE PAGE: the half that stands on the script runtime, which is
/// out of scope with the rest of the scripting satellites. The page itself is ported, in
/// Diligent.Samples.GUISandbox/CodePage.cs: the editors, their language definitions read from
/// Data/Editor/Code, the gutter's breakpoints, and completion from the language's words and the
/// document's own. What is here is what needs a backend, kept so that it comes back with one:
///   - Check: the script compiled as it stands with nothing of it run (ScriptRuntime.Check), the
///     compiler's messages turned into the editor's diagnostics, and the status line it writes.
///   - ParseProblem and RangeOf: a message `code.as(12,4): error: ...` read back into a line, a
///     column and a range over the word there.
///   - The API half of the service: the types and members the backend bound (DescribeBoundApi), a
///     qualifier resolved to a type (`Node@ card` declared in the script), the members offered
///     after `x.` or `x::`, and the hover over a type or a member.
/// The ported page's `Check` says there is no backend, which is what the Beef's said when it was
/// built without one.
class CodePageScripting
{
	/// The section a check compiles the script as: its messages are told from the backend's own.
	private const String cChunk = "code.as";

	/// Borrowed: the host's runtime, which outlives the page (null: no backend).
	private ScriptRuntime mScripts = null;
	private List<ScriptApiType> mApi = new .() ~ DeleteContainerAndItems!(_);
	/// Borrowed, both: the page's tree holds them.
	private CodeEditor mScript = null;
	private Sedulous.GUI.Label mStatus = null;
	private uint32 mChecks = 0;

	/// One error a check reported in the script.
	private struct Found
	{
		public int32 Line = 0;
		public int32 Column = 0;
		public StringView Message = default; // into the runtime's problem, deleted once read

		public this() { }
	}

	public this(ScriptRuntime scripts)
	{
		mScripts = scripts;
		if (mScripts != null)
			mScripts.DescribeBoundApi(mApi);
	}

	/// How many times the script has been checked, for a test.
	public uint32 CheckCount => mChecks;

	/// Compiles the script as it stands, nothing of it run, and shows what the compiler said.
	public void Check()
	{
		if (mScript == null)
			return;
		let diagnostics = scope List<CodeDiagnostic>();
		defer diagnostics.ClearAndDeleteItems();
		let said = scope String();
		// The runtime reports through its Problems, as text: the check's are those it adds, taken
		// back out once read, so the host's list does not grow with every keystroke.
		let first = (mScripts != null) ? mScripts.Problems.Count : 0;
		if (mScripts == null)
			said.Append("No script backend in this build: nothing checks the script");
		else
		{
			let source = scope String();
			mScript.GetText(source);
			let ok = mScripts.Check(cChunk, source);
			let errors = scope List<Found>();
			for (int i = first; i < mScripts.Problems.Count; i++)
			{
				if (ParseProblem(mScripts.Problems[i], let found))
					errors.Add(found);
			}
			for (let e in errors)
				diagnostics.Add(new CodeDiagnostic(RangeOf(e.Line, e.Column), .Error, e.Message));
			if (ok && errors.IsEmpty)
				said.Append("Compiles: no errors");
			else if (errors.Count == 1)
				said.AppendF("1 error: line {}: {}", errors[0].Line, errors[0].Message);
			else
				said.AppendF("{} errors, the first on line {}: {}", errors.Count, errors.IsEmpty ? 0 : errors[0].Line,
					errors.IsEmpty ? default(StringView) : errors[0].Message);
		}
		mScript.SetDiagnostics(diagnostics);
		if (mStatus != null)
			mStatus.Text = said;
		mChecks++;
		// The messages were viewed above (the diagnostics and the status copied them): they go only now.
		if ((mScripts != null) && (mScripts.Problems.Count > first))
		{
			for (int i = first; i < mScripts.Problems.Count; i++)
				delete mScripts.Problems[i];
			mScripts.Problems.RemoveRange(first, mScripts.Problems.Count - first);
		}
	}

	/// One of the runtime's problems, `section(row,col): kind: message`, when it is an error in the
	/// script (the backend's own sections are not the page's).
	private static bool ParseProblem(StringView text, out Found found)
	{
		found = .();
		let open = text.IndexOf('(');
		if ((open < 0) || (text.Substring(0, open) != cChunk))
			return false;
		let close = text.IndexOf("): ", open);
		if (close < 0)
			return false;
		let place = text.Substring(open + 1, close - open - 1);
		let comma = place.IndexOf(',');
		if (comma < 0)
			return false;
		let rest = text.Substring(close + 3);
		let colon = rest.IndexOf(": ");
		if ((colon < 0) || (rest.Substring(0, colon) != "error"))
			return false;
		if (int32.Parse(place.Substring(0, comma)) case .Ok(let line))
			found.Line = line;
		if (int32.Parse(place.Substring(comma + 1)) case .Ok(let column))
			found.Column = column;
		found.Message = rest.Substring(colon + 2);
		return true;
	}

	private static bool IsWordByte(char8 c)
	{
		return ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z')) || ((c >= '0') && (c <= '9')) || (c == '_') || ((uint8)c >= 0x80);
	}

	/// What the compiler's (1-based) line and column point at: the word there, or one character;
	/// the line's text when no column is given.
	private CodeRange RangeOf(int32 line, int32 column)
	{
		let doc = mScript.Document;
		let l = (line > 0) ? Math.Min((uint32)(line - 1), doc.LineCount - 1) : 0;
		let text = doc.LineText(l);
		if (column <= 0)
		{
			uint32 first = 0;
			while ((first < text.Length) && ((text[first] == ' ') || (text[first] == '\t')))
				++first;
			return .(.(l, first), .(l, (uint32)text.Length));
		}
		let c = Math.Min((uint32)(column - 1), (uint32)text.Length);
		uint32 end = c;
		while ((end < text.Length) && IsWordByte(text[end]))
			++end;
		if ((end == c) && (end < text.Length))
			++end;
		return .(.(l, c), .(l, end));
	}

	/// The name before `x.` or `x::` ending at `start` (`statics` for `::`); empty when none.
	private static StringView QualifierBefore(StringView line, uint32 start, ref bool statics)
	{
		uint32 end = Math.Min(start, (uint32)line.Length);
		statics = false;
		if ((end >= 2) && (line[end - 1] == ':') && (line[end - 2] == ':'))
		{
			statics = true;
			end -= 2;
		}
		else if ((end >= 1) && (line[end - 1] == '.'))
			end -= 1;
		else
			return default;
		uint32 begin = end;
		while ((begin > 0) && IsWordByte(line[begin - 1]))
			--begin;
		return line.Substring(begin, end - begin);
	}

	private ScriptApiType FindType(StringView name)
	{
		for (let type in mApi)
		{
			if (type.ScriptName == name)
				return type;
		}
		return null;
	}

	/// A type or namespace by its name, or the type a variable of that name is declared with in the
	/// script (`Node@ card`, `Float3 at`), the last declaration found.
	private ScriptApiType Resolve(CodeDocument document, StringView name)
	{
		if (let type = FindType(name))
			return type;
		ScriptApiType found = null;
		for (uint32 l = 0; l < document.LineCount; l++)
		{
			let text = document.LineText(l);
			for (int at = 0; at + name.Length <= text.Length; at++)
			{
				if ((text.Substring(at, name.Length) != name) || ((at > 0) && IsWordByte(text[at - 1])) ||
					((at + name.Length < text.Length) && IsWordByte(text[at + name.Length])))
					continue;
				// Back over spaces, a handle or reference mark, and spaces, to the type's name.
				int p = at;
				while ((p > 0) && (text[p - 1] == ' '))
					--p;
				while ((p > 0) && ((text[p - 1] == '@') || (text[p - 1] == '&')))
					--p;
				while ((p > 0) && (text[p - 1] == ' '))
					--p;
				int q = p;
				while ((q > 0) && IsWordByte(text[q - 1]))
					--q;
				if ((q == p) || (p == at))
					continue;
				if (let type = FindType(text.Substring(q, p - q)))
					found = type;
			}
		}
		return found;
	}

	private static void AddMembers(ScriptApiType type, bool statics, List<CodeCompletionItem> @out)
	{
		for (let member in type.Members)
		{
			// The API listing has no operator kind: none to skip.
			if (!type.IsNamespace && (member.IsStatic != statics))
				continue;
			bool seen = false; // an overload shows once, with its first signature
			for (let item in @out)
				seen = seen || (item.Label == member.Name);
			if (seen)
				continue;
			CodeCompletionKind kind = .Method;
			if (member.Kind == .Property)
				kind = .Property;
			else if (member.Kind == .Constant)
				kind = .Constant;
			else if (type.IsNamespace || member.IsStatic)
				kind = .Function;
			let item = new CodeCompletionItem();
			item.Label.Set(member.Name);
			item.Kind = kind;
			item.Detail.Set(member.Signature);
			@out.Add(item);
		}
	}

	/// The members after `x.` or `x::`, which the ported page cannot offer without the API.
	public void CompleteMembers(CodeDocument document, CodeCompletionRequest request, List<CodeCompletionItem> @out)
	{
		let line = document.LineText(request.WordStart.Line);
		let start = request.WordStart.Column;
		bool statics = false;
		let qualifier = QualifierBefore(line, start, ref statics);
		if (qualifier.IsEmpty)
			return;
		if (let type = Resolve(document, qualifier))
			AddMembers(type, statics, @out);
	}

	/// What to say of what is at `at`: a type, or the members of a qualifier's type by that name.
	public bool Hover(CodeDocument document, CodePosition at, String @out)
	{
		if (at.Line >= document.LineCount)
			return false;
		let line = document.LineText(at.Line);
		uint32 begin = Math.Min(at.Column, (uint32)line.Length);
		uint32 end = begin;
		while ((begin > 0) && IsWordByte(line[begin - 1]))
			--begin;
		while ((end < line.Length) && IsWordByte(line[end]))
			++end;
		if (begin == end)
			return false;
		let word = line.Substring(begin, end - begin);
		bool statics = false;
		let qualifier = QualifierBefore(line, begin, ref statics);
		if (!qualifier.IsEmpty)
		{
			let type = Resolve(document, qualifier);
			if (type == null)
				return false;
			int shown = 0;
			for (let member in type.Members)
			{
				if ((member.Name != word) || (shown >= 3))
					continue;
				if (shown++ > 0)
					@out.Append('\n');
				@out.AppendF("{}.{}", type.ScriptName, member.Signature.IsEmpty ? member.Name : member.Signature);
			}
			return shown > 0;
		}
		if (let type = FindType(word))
		{
			@out.AppendF("{} {} ({} members)", type.IsNamespace ? "namespace" : "type", type.ScriptName, type.Members.Count);
			return true;
		}
		return false;
	}
}
