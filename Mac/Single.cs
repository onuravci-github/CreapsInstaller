using System.IO.Pipes;

namespace Creaps.Hub;

/// <summary>One Hub at a time: a second start brings the first one to the front and ends.</summary>
public sealed class Single : IDisposable
{
    FileStream held; readonly string pipe; readonly CancellationTokenSource stop = new();

    Single(string folder) => pipe = "CreapsHub-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.UserName + folder)))[..12];

    /// <summary>Null: another Hub with this data folder is open (and was asked to show itself).</summary>
    /// <param name="wait">Started by an update: the old Hub may still be closing.</param>
    public static Single Take(string folder, Action show, TimeSpan wait = default)
    {
        var s = new Single(folder);
        for (var end = DateTime.UtcNow + wait; ; Thread.Sleep(200))
        {
            try { s.held = new FileStream(Path.Combine(Paths.Dir(folder), "hub.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); break; }
            catch (IOException) { if (DateTime.UtcNow >= end) { s.Ask(); return null; } }
            catch (UnauthorizedAccessException e) { Log.Write("single: " + e.Message); return s; }   // no lock possible: rather two Hubs than none
        }
        _ = Task.Run(() => s.Listen(show));
        return s;
    }

    /// <summary>The connection itself is the message; nothing is written, so nothing can wait.</summary>
    void Ask()
    {
        try { using var c = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly); c.Connect(3000); }
        catch (Exception e) { Log.Write("single: the open Hub didn't answer: " + e.Message); }
    }

    async Task Listen(Action show)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var p = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await p.WaitForConnectionAsync(stop.Token);
                show();
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { Log.Write("single: " + e.Message); try { await Task.Delay(1000, stop.Token); } catch { return; } }
        }
    }

    public void Dispose() { stop.Cancel(); held?.Dispose(); }
}
