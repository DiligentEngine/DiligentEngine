using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.RHI.Validation.Tests;

/// Catches what the validation layer reports, so a test can drive misuse and assert on the
/// diagnosis rather than on a side effect.
///
/// Installs itself on construction and takes itself back off when it goes, so one test cannot
/// leave the callback pointing at its own storage. IDisposable where the Beef had a destructor:
/// the callback is PROCESS GLOBAL, so when it comes off is the whole point and cannot be left to
/// the collector.
internal sealed class CapturedMessages : IDisposable
{
    private readonly List<ValidationSeverity> m_severities = [];
    private readonly List<string> m_messages = [];

    public CapturedMessages() =>
        ValidationLog.SetCallback((severity, message) =>
        {
            m_severities.Add(severity);
            m_messages.Add(message);
        });

    public int Count => m_messages.Count;

    public void Dispose() => ValidationLog.SetCallback(null);

    public void Clear()
    {
        m_severities.Clear();
        m_messages.Clear();
    }

    /// Whether anything reported contains fragment, at severity.
    public bool Has(ValidationSeverity severity, string fragment)
    {
        for (int i = 0; i < m_messages.Count; i++)
        {
            if ((m_severities[i] == severity)
                && m_messages[i].Contains(fragment, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public bool HasError(string fragment) => Has(ValidationSeverity.Error, fragment);

    public bool HasWarning(string fragment) => Has(ValidationSeverity.Warning, fragment);

    public int CountOf(ValidationSeverity severity)
    {
        int n = 0;
        foreach (ValidationSeverity s in m_severities)
        {
            if (s == severity)
            {
                n++;
            }
        }

        return n;
    }

    /// Everything captured, for a failure message that says what WAS reported.
    public string Describe()
    {
        if (m_messages.Count == 0)
        {
            return "(nothing was reported)";
        }

        StringBuilder text = new StringBuilder();
        for (int i = 0; i < m_messages.Count; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture,
                $"\n    [{m_severities[i]}] {m_messages[i]}");
        }

        return text.ToString();
    }
}
