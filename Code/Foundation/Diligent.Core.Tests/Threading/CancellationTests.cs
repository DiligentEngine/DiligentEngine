using System;
using System.Threading;
using Xunit;

namespace Diligent.Core.Tests;

/// Cooperative cancelling: whoever may cancel holds a source, the work it started holds that
/// source's token, asks it at its checks, and returns ErrorCode.Cancelled when told.
///
/// The Beef had its own CancelToken and CancelSource for this, and those are dropped for the
/// framework's CancellationTokenSource and CancellationToken, which are the same design with two
/// things Core's could not have: a token is a struct, so there is nothing to reference count and
/// nothing to keep alive, and CancellationToken.None is the "nothing to cancel" the Beef spelled
/// as a null token, which cannot be mistaken for a token that was simply never checked.
///
/// So what is left to test is the engine's side of it: that Cancelled is an error code of its own,
/// and that work on another thread stops at its next check. The Beef's other two cases were about
/// reference counts.
public class CancellationTests
{
    [Fact]
    public void CancelledIsAnErrorCodeOfItsOwn()
    {
        Result status = ErrorCode.Cancelled;
        Assert.True(status.IsError);
        Assert.True(status.TryGetError(out ErrorCode code));
        Assert.Equal(ErrorCode.Cancelled, code);
        Assert.NotEqual(ErrorCode.Unknown, ErrorCode.Cancelled);
    }

    /// Nothing to cancel never cancels, and a token sees its source's Cancel, which stays.
    [Fact]
    public void NothingToCancelNeverCancelsAndACancelStays()
    {
        Assert.False(CancellationToken.None.IsCancellationRequested);

        using CancellationTokenSource source = new CancellationTokenSource();
        CancellationToken token = source.Token;
        Assert.False(token.IsCancellationRequested);

        source.Cancel();
        Assert.True(source.IsCancellationRequested);
        Assert.True(token.IsCancellationRequested);

        source.Cancel(); // twice is once
        Assert.True(token.IsCancellationRequested);
        Assert.True(source.Token.IsCancellationRequested, "a token taken after still sees it");
    }

    [Fact]
    public void WorkOnAnotherThreadStopsAtItsNextCheckOnceItsSourceCancels()
    {
        using CancellationTokenSource source = new CancellationTokenSource();
        CancellationToken token = source.Token;

        int steps = 0;
        bool started = false;
        bool stopped = false;

        Thread worker = new Thread(() =>
        {
            Volatile.Write(ref started, true);
            for (int i = 0; i < 100000000; i++)
            {
                if (token.IsCancellationRequested)
                {
                    Volatile.Write(ref stopped, true);
                    break;
                }

                steps++;
                _ = Thread.Yield();
            }
        });

        worker.Start();
        while (!Volatile.Read(ref started))
        {
            _ = Thread.Yield();
        }

        source.Cancel();
        worker.Join();

        Assert.True(stopped);
        Assert.True(steps < 100000000);
    }
}
