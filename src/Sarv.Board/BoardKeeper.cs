using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;

namespace Sarv.Board;

/// <summary>A file that can be opened on the blackboard.</summary>
/// <param name="Changed">When it was written last.</param>
/// <param name="IsDrawing">It has pictures of the screen with drawings on them, and is no board yet.</param>
public sealed record KeptBoard(string Path, string Title, DateTimeOffset Changed, bool IsDrawing);

/// <summary>
/// Writes the boards to the disk by itself, each to a file of its own, and finds them again. Any thread may use it, but
/// <see cref="List"/> and <see cref="Open"/> wait for the disk, so they are not for the thread of the windows.
/// </summary>
public sealed partial class BoardKeeper
{
    private const string Unfinished = ".part";

    /// <summary>From the last change until it is written. The teacher often writes several blocks in a row.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);

    /// <summary>From the first change that is not written yet. Or an answer without a pause would be written at its end.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    /// <summary>For files that another program holds, such as a virus scanner. All boards together get no more.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1), PatienceAtTheEnd = TimeSpan.FromSeconds(0.3);

    /// <summary>A disk that does not answer must not keep everything else from being deleted.</summary>
    private static readonly TimeSpan ForgettingLimit = TimeSpan.FromSeconds(5);

    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly Func<string, Stream> _create;
    private readonly ITimer _alarm;

    /// <summary>For what is remembered of the boards. Nobody waits for the disk with it.</summary>
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Kept> _boards = [];

    /// <summary>For everything on the disk, so that only one file is written at a time, and none that is being read. Take it first.</summary>
    private readonly Lock _disk = new();
    private readonly HashSet<string> _damaged = [];

    /// <summary>The files are being deleted.</summary>
    private volatile bool _isHeld;
    private bool _isTidy;
    private bool _isTold;

    /// <param name="folder">Only for boards. It is made when there is one to keep.</param>
    public BoardKeeper(string folder, TimeProvider time)
        : this(folder, time, File.Create)
    {
    }

    /// <param name="create">Makes a new file. Tests let it fail.</param>
    internal BoardKeeper(string folder, TimeProvider time, Func<string, Stream> create)
    {
        (_folder, _time, _create) = (folder, time, create);
        _alarm = time.CreateTimer(_ => WriteUnsaved(Patience), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// A board could not be written, with what to tell the student. It is tried again at the next change and with
    /// <see cref="FlushAsync"/>, and told again only after it went well in between. Comes on any thread.
    /// </summary>
    public event Action<string>? Failed;

    public required BoardWords Words { get; init; }

    /// <summary>Where the saved drawings are, which the list has too. Null for none.</summary>
    public string? Drawings { get; init; }

    /// <summary>Lets time pass. Only tests do that in another way.</summary>
    internal Action<TimeSpan> Wait { get; init; } = Thread.Sleep;

    /// <summary>Gives the picture of a saved page with its drawings on it. The pen for those belongs to the screen.</summary>
    public Func<SavedPage, byte[]> Draw { get; init; } = page => page.Png;

    /// <summary>
    /// Call it after every change, in order. Two seconds after the last one the board is written, and ten after the first at
    /// the latest. One that never had anything on it is not kept.
    /// </summary>
    public void Keep(BoardState board)
    {
        lock (_gate)
        {
            if (!_boards.TryGetValue(board.Id, out var kept))
            {
                if (board is { Blocks.Count: 0, Strokes.Count: 0 })
                {
                    return;
                }

                _boards[board.Id] = kept = new();
            }

            if (kept.IsForgotten || kept.HasSeen(board))
            {
                return;
            }

            kept.See(board);
            kept.Unsaved = board;
            kept.Since ??= Now;
            var left = _boards.Values.Min(b => b.Since)!.Value + Longest - Now;
            _alarm.Change(left > Pause ? Pause : left > TimeSpan.Zero ? left : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Writes at once what is not written yet. It never fails: see <see cref="Failed"/>.</summary>
    /// <param name="isQuitting">There is less time for a file that another program holds.</param>
    public Task FlushAsync(bool isQuitting = false) => Task.Run(() => WriteUnsaved(isQuitting ? PatienceAtTheEnd : Patience));

    /// <summary>
    /// For when the student deletes everything: no board of until now is written any more, whoever still changes it. That
    /// goes too for one that is opened or begun while the files are being deleted.
    /// </summary>
    /// <param name="delete">Deletes the files. It runs where this was called from, when the disk is left alone.</param>
    public async Task ForgetAsync(Action delete)
    {
        _isHeld = true;
        try
        {
            ForgetAll();
            try
            {
                await Task.Run(() =>
                {
                    lock (_disk)
                    {
                    }
                }).WaitAsync(ForgettingLimit, _time);
            }
            catch (TimeoutException)
            {
                // What is still being written sees at its end that nobody wants it.
            }

            delete();
        }
        finally
        {
            ForgetAll();
            _isHeld = false;
        }
    }

    /// <summary>Whether this is the board as it is now. Else it has changed since it was opened.</summary>
    internal bool IsNewest(BoardState board)
    {
        lock (_gate)
        {
            return !_boards.TryGetValue(board.Id, out var kept) || kept.IsForgotten || kept.HasSeen(board);
        }
    }

    /// <summary>The file of a board, or null when it has none yet.</summary>
    public string? PathOf(Guid board)
    {
        lock (_gate)
        {
            return _boards.GetValueOrDefault(board)?.Path;
        }
    }

    /// <summary>The boards and the saved drawings, the newest first. Only the beginning of each file is read.</summary>
    /// <param name="most">How many are enough.</param>
    public IReadOnlyList<KeptBoard> List(int most = int.MaxValue)
    {
        lock (_disk)
        {
            Tidy();
            return
            [
                .. Files(_folder, BoardFile.Extension).Concat(Files(Drawings, SavedDrawingFile.Extension))
                    .OrderByDescending(f => f.LastWriteTimeUtc).Select(Look).OfType<KeptBoard>().Take(most),
            ];
        }
    }

    /// <summary>
    /// Gives a board as it was left. Of a saved drawing it makes a new one, with a picture for each page. When something in
    /// the file cannot be read, it is a copy, and the file stays as it is: the next change would write it without that.
    /// </summary>
    /// <param name="page">The size of a page of that new one.</param>
    /// <exception cref="NotSupportedException">The file was made by another version.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, or not one of ours.</exception>
    public BoardState Open(string path, SizeD? page = null)
    {
        lock (_disk)
        {
            Tidy();
            if (IsDrawing(path))
            {
                return Seen(FromDrawing(path, page ?? new(1536, 960)), null);
            }

            lock (_gate)
            {
                // What could not be written yet is newer than the file.
                if (_boards.Values.FirstOrDefault(b => IsSame(b.Path, path)) is { Unsaved: { } newest })
                {
                    return newest;
                }
            }

            using var file = Read(path);
            var board = BoardFile.Read(file, out var skipped);
            if (skipped.Count > 0)
            {
                Trace.TraceWarning($"Left out of the copy of a saved board: {skipped.Count} blocks");
                return Seen(board with { Id = Guid.NewGuid() }, null);
            }

            return Seen(board, path);
        }
    }

    private TimeSpan Now => _time.GetElapsedTime(0);

    private static FileStream Read(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static bool IsDrawing(string path) => IsSame(Path.GetExtension(path), SavedDrawingFile.Extension);

    /// <summary>As Windows compares names of files.</summary>
    private static bool IsSame(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<FileInfo> Files(string? folder, string extension)
    {
        try
        {
            return folder is null || !Directory.Exists(folder) ? [] : new DirectoryInfo(folder).GetFiles("*" + extension);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"A folder could not be listed: {e}");
            return [];
        }
    }

    /// <summary>Null for a file that cannot be opened. It stays where it is: perhaps somebody can still save something of it.</summary>
    private KeptBoard? Look(FileInfo file)
    {
        try
        {
            using var from = Read(file.FullName);
            if (IsDrawing(file.FullName))
            {
                return new(file.FullName, Words.Drawing, SavedDrawingFile.ReadSavedAt(from), true);
            }

            var head = BoardFile.ReadHead(from);
            return new(file.FullName, head.Title.Length > 0 ? head.Title : Words.Untitled(head.Made), new(file.LastWriteTimeUtc), false);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            if (_damaged.Add(file.FullName))
            {
                // Its name is its title, and that is nobody's business.
                Trace.TraceWarning($"Left out of the list of boards: {e.GetType().FullName}");
            }

            return null;
        }
    }

    private BoardState FromDrawing(string path, SizeD page)
    {
        using var file = Read(path);
        var blocks = SavedDrawingFile.Read(file).Pages.Select((p, i) =>
            new BoardBlock($"b{i + 1}", default, Writer.Student, new Picture(Words.Screen, Words.Screen)) { Picture = new(Draw(p), p.Width, p.Height, "", null) });
        return new(Guid.NewGuid(), "", _time.GetUtcNow(), page, [.. blocks], [], []);
    }

    /// <summary>Remembers a board as it was opened, so that only a change makes it worth writing.</summary>
    private BoardState Seen(BoardState board, string? path)
    {
        lock (_gate)
        {
            if (_boards.TryGetValue(board.Id, out var known) && (known.IsForgotten || !IsSame(known.Path, path)))
            {
                // The student made a copy of the file. Two boards of one name would be written over each other.
                board = board with { Id = Guid.NewGuid() };
            }

            if (!_boards.TryGetValue(board.Id, out var kept))
            {
                _boards[board.Id] = kept = new() { Path = path };
            }

            kept.See(board);
            return board;
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "Whatever went wrong, the student is told, the teacher goes on, and it is tried again.")]
    private void WriteUnsaved(TimeSpan patience)
    {
        string? problem = null;
        lock (_disk)
        {
            if (_isHeld)
            {
                return;
            }

            Tidy();
            List<Kept> all;
            lock (_gate)
            {
                all = [.. _boards.Values];
            }

            var hasWritten = false;
            foreach (var kept in all)
            {
                // Only now, for meanwhile it may have changed again.
                if (kept.Unsaved is not { } board)
                {
                    continue;
                }

                try
                {
                    Write(kept, board, ref patience);
                    hasWritten = true;
                    lock (_gate)
                    {
                        kept.Unsaved = ReferenceEquals(kept.Unsaved, board) ? null : kept.Unsaved;
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Trace.TraceWarning($"A board could not be written: {e}");
                    problem = FullDisk.IsWhy(e) ? Words.NotKeptDiskFull : Words.NotKept;
                }

                lock (_gate)
                {
                    // What came meanwhile has its time from here on. What failed waits for the next change.
                    kept.Since = kept.Unsaved is null || ReferenceEquals(kept.Unsaved, board) ? null : Now;
                }
            }

            (problem, _isTold) = (_isTold ? null : problem, problem is not null || (_isTold && !hasWritten));
        }

        if (problem is not null)
        {
            Failed?.Invoke(problem);
        }
    }

    /// <summary>
    /// To a file beside the old one, which takes its place when all of it is on the disk. So whatever goes wrong, the last
    /// good one is there.
    /// </summary>
    private void Write(Kept kept, BoardState board, ref TimeSpan patience)
    {
        Directory.CreateDirectory(_folder);
        var path = kept.Path ?? FreePath(board);
        lock (_gate)
        {
            // Also when it fails now: no other board may take the name.
            kept.Path = path;
        }

        var beside = path + Unfinished;
        if (!ReferenceEquals(kept.Finished, board) || !File.Exists(beside))
        {
            kept.Finished = null;
            try
            {
                using var to = _create(beside);
                BoardFile.Write(to, board);
                if (to is FileStream file)
                {
                    file.Flush(flushToDisk: true);
                }
            }
            catch
            {
                Remove(beside);
                throw;
            }

            kept.Finished = board;
        }

        if (kept.IsForgotten)
        {
            Remove(beside);
        }
        else
        {
            Replace(path, beside, ref patience);
        }

        kept.Finished = null;
    }

    /// <summary>
    /// Virus scanners and programs that copy files to a cloud look at every new file, and hold it for a moment. When this
    /// fails, the finished file stays beside the old one: for the next try, or for the next run.
    /// </summary>
    private void Replace(string path, string finished, ref TimeSpan patience)
    {
        for (var pause = TimeSpan.FromMilliseconds(50); ; pause *= 2)
        {
            try
            {
                File.Move(finished, path, overwrite: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && patience > TimeSpan.Zero)
            {
                pause = pause < patience ? pause : patience;
                patience -= pause;
                Wait(pause);
            }
        }
    }

    private string FreePath(BoardState board)
    {
        var name = NameFor(board.Title) is { Length: > 0 } given ? given : NameFor(Words.Untitled(board.Made));
        HashSet<string> taken;
        lock (_gate)
        {
            taken = new(_boards.Values.Select(b => b.Path).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        }

        var path = PathFor(name);
        for (var i = 2; taken.Contains(path) || File.Exists(path); i++)
        {
            path = PathFor($"{name} ({i})");
        }

        return path;

        string PathFor(string name) => Path.Combine(_folder, name + BoardFile.Extension);
    }

    /// <summary>Empty when nothing of it can be the name of a file.</summary>
    private static string NameFor(string title)
    {
        var allowed = string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c));
        var name = string.Join(' ', allowed.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.');
        return Device().IsMatch(name) ? "" : name;
    }

    /// <summary>Names that Windows keeps for devices, whatever follows the dot.</summary>
    [GeneratedRegex(@"^(con|prn|aux|nul|com[\d¹²³]|lpt[\d¹²³])\s*(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Device();

    /// <summary>
    /// Once in every run: removes what was being written when the PC went off. What was finished, and only waited for the
    /// old file to be free, takes its place now. Call it with the disk.
    /// </summary>
    private void Tidy()
    {
        if (_isTidy)
        {
            return;
        }

        _isTidy = true;
        foreach (var file in Files(_folder, BoardFile.Extension + Unfinished))
        {
            var path = file.FullName[..^Unfinished.Length];
            try
            {
                using (var from = Read(file.FullName))
                {
                    // The end of a zip says what is in it, so half a file is no board.
                    BoardFile.ReadHead(from);
                }

                if (File.GetLastWriteTimeUtc(path) <= file.LastWriteTimeUtc)
                {
                    File.Move(file.FullName, path, overwrite: true);
                }
                else
                {
                    Remove(file.FullName);
                }
            }
            catch (InvalidDataException)
            {
                Remove(file.FullName);
            }
            catch (NotSupportedException)
            {
                // Another version of Sarv finished it, and will put it in its place.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // It is still held. The next use of the disk tries it again.
                _isTidy = false;
            }
        }
    }

    private void ForgetAll()
    {
        lock (_gate)
        {
            foreach (var kept in _boards.Values)
            {
                (kept.IsForgotten, kept.Unsaved, kept.Since) = (true, null, null);
            }
        }
    }

    private static void Remove(string unfinished)
    {
        try
        {
            File.Delete(unfinished);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"An unfinished file could not be removed: {e}");
        }
    }

    /// <summary>What is known of a board. Where nothing else is said, it is changed only with the gate.</summary>
    private sealed class Kept
    {
        private readonly WeakReference<BoardState?> _seen = new(null);

        /// <summary>Null until it is written for the first time.</summary>
        public string? Path { get; set; }

        /// <summary>The newest state, while it is not on the disk.</summary>
        public volatile BoardState? Unsaved;

        /// <summary>When the first change came that nobody has tried to write yet.</summary>
        public TimeSpan? Since { get; set; }

        /// <summary>The state that is whole in the file beside its own, and only has to take its place. Used with the disk.</summary>
        public BoardState? Finished { get; set; }

        public volatile bool IsForgotten;

        /// <summary>Whether this is the state that came last. Most calls are about something else on the board.</summary>
        public bool HasSeen(BoardState board) => _seen.TryGetTarget(out var last) && ReferenceEquals(last, board);

        /// <summary>Its pictures are large, so nothing of it is held here once it is written.</summary>
        public void See(BoardState board) => _seen.SetTarget(board);
    }
}
