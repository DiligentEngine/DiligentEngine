using System;
using System.Collections.Generic;
using Diligent.Run;

namespace Diligent.Engine.Run;

/// A service every run gets: its type, and what installs one into a run.
public readonly struct RunServiceContribution
{
    public RunServiceContribution(string id, Type type, Action<RunBase> install)
    {
        Id = id;
        Type = type;
        Install = install;
    }

    /// What it is called, for logs.
    public string Id { get; }

    public Type Type { get; }

    /// The Beef took a FUNCTION POINTER here, which is its way of saying "no captured state"; a
    /// delegate is the same thing in C# and lets a plugin install from a closure over its own
    /// module, which is what a plugin's per run state actually needs.
    public Action<RunBase> Install { get; }
}

/// The services a run gets from outside its own members: each contribution installs one into a run
/// (a plugin's per run state, such as a dialogue runner), as a scene's managers come from the scene
/// contributions. Every application run installs them all as it is made. A contribution added while
/// runs exist (a plugin loading under a running game) is installed into those runs at once, and one
/// removed (the plugin unloading) is taken out of every live run, so no run keeps a service whose
/// code is gone.
public sealed class RunServiceContributions
{
    /// The process's.
    public static RunServiceContributions Global { get; } = new RunServiceContributions();

    private readonly List<Entry> m_contributions = [];

    /// BORROWED: the live runs, each forgetting itself as it goes (Detach).
    private readonly List<RunBase> m_runs = [];

    private ulong m_nextToken = 1;

    public int Count => m_contributions.Count;

    /// Adds `contribution` and installs it into every live run; its token for Remove (0, nothing
    /// added, for one with no type or no install).
    public ulong Add(RunServiceContribution contribution)
    {
        if ((contribution.Type == null) || (contribution.Install == null))
        {
            return 0;
        }

        ulong token = m_nextToken++;
        m_contributions.Add(new Entry(token, contribution));
        foreach (RunBase run in m_runs)
        {
            contribution.Install(run);
        }

        return token;
    }

    /// Removes the contribution `token`, taking its service out of every live run.
    public void Remove(ulong token)
    {
        for (int i = 0; i < m_contributions.Count; i++)
        {
            if (m_contributions[i].Token != token)
            {
                continue;
            }

            Type type = m_contributions[i].Contribution.Type;
            m_contributions.RemoveAt(i);
            foreach (RunBase run in m_runs)
            {
                run.RemoveService(type);
            }

            return;
        }
    }

    /// Installs every contribution into `run` and keeps it as a live run (a run's construction).
    public void Attach(RunBase run)
    {
        if (m_runs.Contains(run))
        {
            return;
        }

        m_runs.Add(run);
        foreach (Entry entry in m_contributions)
        {
            entry.Contribution.Install(run);
        }
    }

    /// Forgets `run` (its disposal): its services go with it.
    public void Detach(RunBase run) => m_runs.Remove(run);

    private readonly struct Entry
    {
        public Entry(ulong token, RunServiceContribution contribution)
        {
            Token = token;
            Contribution = contribution;
        }

        public ulong Token { get; }

        public RunServiceContribution Contribution { get; }
    }
}
