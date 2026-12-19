using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace DayNew.Services;

public sealed record CompletionUndoEvent(string TaskId, DateTime? ForDate, bool Done);

/// <summary>撤销与重做共享未变日程的只读快照，完成记录只追加冲抵事件。</summary>
public sealed class UndoManager
{
    public const int MaxEntries = 40;

    private sealed record UndoEntry(
        string Label,
        Snapshot Before,
        Snapshot After,
        IReadOnlyList<CompletionUndoEvent> Completions);

    private readonly List<UndoEntry> _undoStack = new();
    private readonly List<UndoEntry> _redoStack = new();

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public string? NextUndoLabel => _undoStack.Count > 0 ? _undoStack[^1].Label : null;
    public string? NextRedoLabel => _redoStack.Count > 0 ? _redoStack[^1].Label : null;

    public sealed class Snapshot
    {
        private static readonly JsonSerializerOptions Options = new(StoreFile.JsonOptions) { WriteIndented = false };
        private readonly byte[] _metadata;
        private readonly ScheduleDto[] _schedules;

        internal Snapshot(DayStore store, Snapshot? previous)
        {
            _schedules = new ScheduleDto[store.Schedules.Count];
            for (var i = 0; i < _schedules.Length; i++)
            {
                var task = store.Schedules[i];
                var prior = previous is not null && i < previous._schedules.Length ? previous._schedules[i] : null;
                if (prior?.Id != task.Id || prior.Hlc != task.Hlc)
                    store.BaselineSchedules.TryGetValue(task.Id, out prior);
                _schedules[i] = StoreFile.CaptureSchedule(task, prior, shareUnchanged: true, out _);
            }
            using var buffer = new MemoryStream();
            using (var output = new BrotliStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
                JsonSerializer.Serialize(output, StoreFile.ToRawSnapshotDto(store, includeActiveSchedules: false), Options);
            _metadata = buffer.ToArray();
        }

        public bool Matches(Snapshot other)
        {
            if (_schedules.Length != other._schedules.Length || !_metadata.AsSpan().SequenceEqual(other._metadata)) return false;
            for (var i = 0; i < _schedules.Length; i++)
                if (!StoreFile.SameSchedule(_schedules[i], other._schedules[i])) return false;
            return true;
        }

        internal void Restore(DayStore store)
        {
            using var buffer = new MemoryStream(_metadata, writable: false);
            using var input = new BrotliStream(buffer, CompressionMode.Decompress);
            var dto = JsonSerializer.Deserialize<StoreDto>(input, Options)!;
            dto.Schedules.InsertRange(0, _schedules);
            StoreFile.ApplyUndoSnapshot(dto, store);
        }
    }

    public Snapshot Capture(DayStore store) => new(store, _undoStack.Count == 0 ? null : _undoStack[^1].After);

    public void Push(
        string label,
        Snapshot before,
        Snapshot after,
        IReadOnlyList<CompletionUndoEvent>? completions = null)
    {
        var events = completions ?? Array.Empty<CompletionUndoEvent>();
        if (before.Matches(after) && events.Count == 0) return;

        if (_undoStack.Count > 0 && _undoStack[^1].After.Matches(before)) before = _undoStack[^1].After;
        _redoStack.Clear();
        _undoStack.Add(new UndoEntry(label, before, after, events));
        if (_undoStack.Count > MaxEntries)
            _undoStack.RemoveAt(0);
    }

    public bool TryUndo(DayStore store, CompletionLog history, out string label)
    {
        label = "";
        if (_undoStack.Count == 0) return false;

        var entry = _undoStack[^1];
        entry.Before.Restore(store);
        _undoStack.RemoveAt(_undoStack.Count - 1);

        foreach (var ev in entry.Completions)
            history.Append(ev.TaskId, ev.ForDate, !ev.Done);

        _redoStack.Add(entry);
        if (_redoStack.Count > MaxEntries)
            _redoStack.RemoveAt(0);

        label = entry.Label;
        return true;
    }

    public bool TryRedo(DayStore store, CompletionLog history, out string label)
    {
        label = "";
        if (_redoStack.Count == 0) return false;

        var entry = _redoStack[^1];
        entry.After.Restore(store);
        _redoStack.RemoveAt(_redoStack.Count - 1);

        foreach (var ev in entry.Completions)
            history.Append(ev.TaskId, ev.ForDate, ev.Done);

        _undoStack.Add(entry);
        if (_undoStack.Count > MaxEntries)
            _undoStack.RemoveAt(0);

        label = entry.Label;
        return true;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }
}
