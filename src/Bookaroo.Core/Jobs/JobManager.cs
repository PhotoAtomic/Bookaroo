using System.Collections.Concurrent;
using Bookaroo.Core.Models;
using Bookaroo.Core.Pipeline;

namespace Bookaroo.Core.Jobs;

public enum JobStatus { Queued, Running, Done, Error }

public sealed class Job
{
    private readonly List<string> _log = [];

    public string Id { get; } = Guid.NewGuid().ToString("N")[..8];
    public required GenerationRequest Request { get; init; }
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.Now;

    public JobStatus Status { get; internal set; } = JobStatus.Queued;
    public string Stage { get; internal set; } = "";
    public double Percent { get; internal set; }
    public PaperResult? Result { get; internal set; }
    public string? Error { get; internal set; }

    public IReadOnlyList<string> Log
    {
        get { lock (_log) return [.. _log]; }
    }

    internal void AppendLog(string line)
    {
        lock (_log)
        {
            _log.Add($"{DateTimeOffset.Now:HH:mm:ss}  {line}");
            if (_log.Count > 200)
                _log.RemoveAt(0);
        }
    }
}

/// <summary>In-process job registry: one generation at a time, state pushed via <see cref="Changed"/>.</summary>
public sealed class JobManager(PaperGenerator generator)
{
    private readonly ConcurrentDictionary<string, Job> _jobs = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Raised on every job state change (progress, completion, failure).</summary>
    public event Action? Changed;

    public IReadOnlyCollection<Job> All => _jobs.Values.OrderByDescending(j => j.CreatedAt).ToList();

    public Job? Get(string id) => _jobs.GetValueOrDefault(id);

    public Job Start(GenerationRequest request)
    {
        var job = new Job { Request = request };
        _jobs[job.Id] = job;
        _ = RunAsync(job);
        return job;
    }

    private async Task RunAsync(Job job)
    {
        await _gate.WaitAsync();
        try
        {
            job.Status = JobStatus.Running;
            Notify();

            var progress = new Progress<JobProgress>(p =>
            {
                job.Stage = p.Stage;
                job.Percent = p.Percent;
                if (p.LogLine is not null)
                    job.AppendLog(p.LogLine);
                Notify();
            });

            job.Result = await generator.GenerateAsync(job.Request, progress, CancellationToken.None);
            job.Status = JobStatus.Done;
            job.Percent = 1.0;
        }
        catch (Exception ex)
        {
            job.Status = JobStatus.Error;
            job.Error = ex.Message;
            job.AppendLog($"Errore: {ex.Message}");
        }
        finally
        {
            _gate.Release();
            Notify();
        }
    }

    private void Notify() => Changed?.Invoke();
}
