using Sarv.Core.Teaching;

namespace Sarv.Shell.Logic;

/// <summary>
/// Opens and closes the island, and says when it needs the keyboard and when it is done with it. It never asks for the
/// keyboard unless the student clicked. Use it from one thread.
/// </summary>
/// <param name="onThread">Runs something on that thread. Times that run out come on other threads.</param>
internal sealed class IslandControl(TimeProvider time, Action<Action> onThread)
{
    private static readonly TimeSpan RestToOpen = TimeSpan.FromMilliseconds(300);

    /// <summary>Long enough that a pointer slipping off the edge does not close it.</summary>
    private static readonly TimeSpan GoneToClose = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan OfferStays = TimeSpan.FromSeconds(8);

    private readonly HashSet<object> _waiting = [];
    private object? _pointer;
    private object? _ending;
    private IslandView? _shown;
    private bool _isPointerHere;
    private bool _hasKeyboard;
    private bool _isBusy;

    /// <summary><see cref="IsOpen"/> or <see cref="IsTyping"/> changed.</summary>
    public event Action? Changed;

    /// <summary>The student clicked and wants to type.</summary>
    public event Action? KeyboardWanted;

    /// <summary>The student's own window should get the keyboard back.</summary>
    public event Action? KeyboardDone;

    /// <summary>The problem or the message on show has been there long enough.</summary>
    public event Action? MessageOver;

    public bool IsOpen { get; private set; }

    /// <summary>The student clicked and has the keyboard here.</summary>
    public bool IsTyping => _hasKeyboard;

    /// <param name="shown">What the island shows of it.</param>
    public void Follow(TeacherView teacher, IslandView shown)
    {
        var isBusy = teacher.State is not (TeacherState.Idle or TeacherState.Problem);
        if (isBusy && !_isBusy)
        {
            // The question is asked. The island has better things to show, and the student goes on in their own window.
            Cancel(ref _pointer);
            Close();
        }

        _isBusy = isBusy;
        var isNew = _shown?.GoesAwayAfter != shown.GoesAwayAfter || _shown?.Text != shown.Text;
        _shown = shown;
        if (isNew)
        {
            CountDown();
        }
    }

    public void PointerCame()
    {
        _isPointerHere = true;
        Cancel(ref _ending);
        Cancel(ref _pointer);
        if (!IsOpen && !_isBusy)
        {
            After(RestToOpen, ref _pointer, () => SetOpen(true));
        }
    }

    public void PointerWent()
    {
        _isPointerHere = false;
        Cancel(ref _pointer);
        if (_shown?.GoesAwayAfter is not null)
        {
            CountDown();
        }
        else if (IsOpen && !_hasKeyboard)
        {
            After(GoneToClose, ref _pointer, Close);
        }
    }

    public void Click()
    {
        if (_isBusy)
        {
            return;
        }

        Cancel(ref _pointer);
        Cancel(ref _ending);
        var wantsKeyboard = !_hasKeyboard;
        Set(open: true, keyboard: true);
        if (wantsKeyboard)
        {
            KeyboardWanted?.Invoke();
        }
    }

    public void Close()
    {
        var hadKeyboard = _hasKeyboard;
        Set(open: false, keyboard: false);
        if (hadKeyboard)
        {
            KeyboardDone?.Invoke();
        }

        CountDown();
    }

    /// <summary>The student went to another window, which has the keyboard now.</summary>
    public void KeyboardLost()
    {
        Set(open: false, keyboard: false);
        CountDown();
    }

    /// <summary>Windows did not let the island have the keyboard.</summary>
    public void KeyboardRefused()
    {
        Set(IsOpen, keyboard: false);
        CountDown();
    }

    /// <summary>The student may want to type instead of talking. They have to click first.</summary>
    public void OfferTextBox()
    {
        SetOpen(true);
        CountDown();
    }

    /// <summary>Lets what is on show go after its time, but not while the student is at it.</summary>
    private void CountDown()
    {
        Cancel(ref _ending);
        if (_isPointerHere || _hasKeyboard)
        {
            return;
        }

        if (_shown?.GoesAwayAfter is { } stays)
        {
            After(stays, ref _ending, () =>
            {
                SetOpen(false);
                MessageOver?.Invoke();
            });
        }
        else if (IsOpen)
        {
            After(OfferStays, ref _ending, Close);
        }
    }

    private void SetOpen(bool open) => Set(open, _hasKeyboard);

    private void Set(bool open, bool keyboard)
    {
        if ((IsOpen, _hasKeyboard) != (open, keyboard))
        {
            (IsOpen, _hasKeyboard) = (open, keyboard);
            Changed?.Invoke();
        }
    }

    private void After(TimeSpan wait, ref object? slot, Action action)
    {
        var ticket = new object();
        slot = ticket;
        _waiting.Add(ticket);
        ITimer? timer = null;
        timer = time.CreateTimer(_ => onThread(() =>
        {
            timer?.Dispose();

            // Whoever cancelled it may have done so while it was on its way to this thread.
            if (_waiting.Remove(ticket))
            {
                action();
            }
        }), null, wait, Timeout.InfiniteTimeSpan);
    }

    private void Cancel(ref object? slot)
    {
        if (slot is not null)
        {
            _waiting.Remove(slot);
            slot = null;
        }
    }
}
