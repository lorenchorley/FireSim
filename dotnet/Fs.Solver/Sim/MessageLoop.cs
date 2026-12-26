// The event loop the TypeScript gets from the browser (setTimeout, queueMicrotask, a Web Worker), for the controllers of
// client.ts: one action at a time, in order; microtasks run before the next task.
namespace Fs.Solver.Sim;

internal sealed class MessageLoop
{
    readonly Queue<Action> _tasks = new();
    readonly Queue<Action> _micro = new();
    readonly object _gate = new();
    readonly bool _ownThread;
    bool _pumping;
    bool _stopped;

    /// <summary>With its own thread (the Web Worker), else on the thread pool, one action at a time.</summary>
    public MessageLoop(bool ownThread)
    {
        _ownThread = ownThread;
        if (ownThread) new Thread(Run) { IsBackground = true, Name = "FireSim simulation" }.Start();
    }

    public void Post(Action action) => Add(_tasks, action);

    public void PostMicro(Action action) => Add(_micro, action);

    /// <summary>Drop what waits and end the thread after the action in progress.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _tasks.Clear();
            _micro.Clear();
            Monitor.PulseAll(_gate);
        }
    }

    void Add(Queue<Action> queue, Action action)
    {
        lock (_gate)
        {
            if (_stopped) return;
            queue.Enqueue(action);
            if (_ownThread) Monitor.Pulse(_gate);
            else if (!_pumping)
            {
                _pumping = true;
                ThreadPool.QueueUserWorkItem(static loop => loop.Pump(), this, preferLocal: false);
            }
        }
    }

    bool Take(out Action action)
    {
        if (_micro.TryDequeue(out action!)) return true;
        return _tasks.TryDequeue(out action!);
    }

    static void Invoke(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[FireSim] message loop action failed: {e}");
        }
    }

    void Pump()
    {
        while (true)
        {
            Action action;
            lock (_gate)
            {
                if (_stopped || !Take(out action))
                {
                    _pumping = false;
                    return;
                }
            }
            Invoke(action);
        }
    }

    void Run()
    {
        while (true)
        {
            Action action;
            lock (_gate)
            {
                while (true)
                {
                    if (_stopped) return;
                    if (Take(out action)) break;
                    Monitor.Wait(_gate);
                }
            }
            Invoke(action);
        }
    }
}
