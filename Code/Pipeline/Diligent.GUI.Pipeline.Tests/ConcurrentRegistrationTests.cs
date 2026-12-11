using System.Collections.Generic;
using System.Threading;
using Xunit;

namespace Diligent.GUI.Pipeline.Tests;

/// Validation on several threads at once, as a cook's workers run it. The element types register on
/// the first validation of the process, so the registration this measures has to be the first in it:
/// the suite's classes share one non parallel collection, and this case starts its own threads from
/// nothing registered.
[Collection("GuiPipeline")]
public sealed class ConcurrentRegistrationTests
{
    /// Elements from the end of each library's registration: a worker that went on before the set was
    /// whole would not know them.
    private const string Markup = """
        <Panel>
            <TableView/>
            <TableItem/>
            <ToolBar/>
            <CodeEditor/>
        </Panel>
        """;

    private const int Threads = 8;

    [Fact]
    public void ValidationsStartedTogetherEachSeeTheWholeElementSet()
    {
        Starter starter = new Starter();
        List<Worker> workers = [];
        List<Thread> threads = [];
        for (int i = 0; i < Threads; i++)
        {
            Worker worker = new Worker();
            workers.Add(worker);
            Thread thread = new Thread(() => worker.Run(starter));
            threads.Add(thread);
            thread.Start();
        }

        while (Volatile.Read(ref starter.Ready) < Threads)
        {
            _ = Thread.Yield();
        }

        Volatile.Write(ref starter.Go, true);
        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        foreach (Worker worker in workers)
        {
            Assert.True(worker.Valid, worker.Said);
            Assert.Equal(0, worker.Diagnostics);
        }
    }

    /// Holds the workers until every one is waiting, then lets them go together.
    private sealed class Starter
    {
        public int Ready;

        public bool Go;
    }

    /// One thread's validation, started with the others.
    private sealed class Worker
    {
        public bool Valid { get; private set; }

        public int Diagnostics { get; private set; } = -1;

        public string Said { get; private set; } = string.Empty;

        public void Run(Starter starter)
        {
            _ = Interlocked.Increment(ref starter.Ready);
            while (!Volatile.Read(ref starter.Go))
            {
                _ = Thread.Yield();
            }

            List<GuiDiagnostic> found = [];
            Valid = GuiPipeline.ValidateDocument(Markup, found);
            Diagnostics = found.Count;
            System.Text.StringBuilder said = new System.Text.StringBuilder();
            foreach (GuiDiagnostic diagnostic in found)
            {
                _ = said.Append(diagnostic.Message).Append(" | ");
            }

            Said = said.ToString();
        }
    }
}
