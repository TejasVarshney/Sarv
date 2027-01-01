using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Sarv.Core.Geometry;
using Windows.System;

namespace Sarv.Board;

/// <summary>
/// Lies over the writing and can be seen only where the student types. It takes in what the pointer does, and tells it to
/// <see cref="BoardTools"/> as plain values.
/// </summary>
internal sealed partial class BoardPaper : Canvas
{
    /// <summary>Notes are short. A whole page that is pasted would become too small to read.</summary>
    private const int MostLetters = 2000;

    /// <summary>Between the letters and the frame of the text box.</summary>
    private const double Beside = 14, Above = 7;

    /// <summary>A frame drawn by hand. It is stretched to any size, and its line stays as thin as it is.</summary>
    private const string Frame =
        "M 0.4,1.2 C 28,0.2 66,1.4 99.7,0.5 C 100.1,31 99.3,68 99.7,99.2 C 70,100 33,98.9 0.3,99.6 C 0.8,69 0,32 0.4,1.2 Z";

    private readonly TextBox _box;
    private readonly Grid _ground;
    private readonly InputCursor _arrow = InputSystemCursor.Create(InputSystemCursorShape.Arrow), _cross = InputSystemCursor.Create(InputSystemCursorShape.Cross);
    private BoardTools? _tools;
    private OpenText? _shown;

    /// <summary>The thread that watches the keyboard reads it.</summary>
    private volatile bool _composes;

    public BoardPaper(BoardWords words, ChalkBrushes brushes)
    {
        var clear = new SolidColorBrush(Colors.Transparent);
        Background = clear;
        _box = new()
        {
            FontFamily = ChalkBrushes.Hand, Foreground = brushes.Student, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = MostLetters,
            IsSpellCheckEnabled = false, PlaceholderText = words.WriteHere, Padding = default, BorderThickness = default, MinHeight = 0,
            Margin = new(Beside, Above, Beside, Above),
        };
        foreach (var state in new[] { "", "PointerOver", "Focused" })
        {
            _box.Resources[$"TextControlBackground{state}"] = clear;
            _box.Resources[$"TextControlBorderBrush{state}"] = clear;
            _box.Resources[$"TextControlForeground{state}"] = brushes.Student;
            _box.Resources[$"TextControlPlaceholderForeground{state}"] = brushes.Faint;
        }

        _box.Resources["TextControlBorderThemeThickness"] = _box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        AutomationProperties.SetName(_box, words.WriteHere);

        // At once, and not only when it is drawn: the board can be closed right after a letter.
        _box.TextChanging += (_, _) => _shown?.Typed = _box.Text;
        _box.TextCompositionStarted += (_, _) => _composes = true;
        _box.TextCompositionEnded += (_, _) => _composes = false;
        _box.LostFocus += (_, _) => _composes = false;
        _box.SelectionChanged += (_, _) => Uncover();
        _box.PreviewKeyDown += OnKeyInBox;

        var frame = ChalkBrushes.Drawn(Frame, brushes.Student, 1.5);
        (frame.Stretch, frame.Fill, frame.IsHitTestVisible) = (Stretch.Fill, brushes.Board, false);
        _ground = new() { Background = clear, Visibility = Visibility.Collapsed, Children = { new Canvas { Children = { frame } }, _box } };
        _ground.SizeChanged += (_, e) =>
        {
            (frame.Width, frame.Height) = (e.NewSize.Width, e.NewSize.Height);
            Uncover();
        };
        Children.Add(_ground);

        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCanceled += OnLost;
        PointerCaptureLost += OnLost;
        PointerWheelChanged += OnWheel;
        DoubleTapped += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, this))
            {
                _tools?.DoubleClick(At(e.GetPosition(this)), KindOf(e.PointerDeviceType));
                e.Handled = true;
            }
        };
    }

    /// <summary>The student pressed on the board, so the keys are for it from now on.</summary>
    public event Action? Pressed;

    /// <summary>A text box came or went.</summary>
    public event Action? TextBoxChanged;

    /// <summary>What has the keyboard while the student types. Null when no text box is open.</summary>
    public Control? TextBox => _shown is null ? null : _box;

    /// <summary>A word is being put together in the text box, as when Hindi is typed in Latin letters. Any thread may ask.</summary>
    public bool IsComposing => _composes;

    public BoardTools Tools
    {
        set
        {
            if (_tools is { } before)
            {
                before.Changed -= Follow;
                before.View.Changed -= OnView;
            }

            _tools = value;
            value.Changed += Follow;
            value.View.Changed += OnView;
            Follow();
        }
    }

    private static Pt At(global::Windows.Foundation.Point point) => new(point.X, point.Y);

    private static PointerKind KindOf(PointerDeviceType device) => device switch
    {
        PointerDeviceType.Touch => PointerKind.Finger,
        PointerDeviceType.Pen => PointerKind.Pen,
        _ => PointerKind.Mouse,
    };

    /// <summary>Only a pen can tell. Windows says 0.5 for all others.</summary>
    private static double? PressureOf(PointerPoint point) =>
        point.PointerDeviceType == PointerDeviceType.Pen && point.Properties.Pressure > 0 ? point.Properties.Pressure : null;

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!ReferenceEquals(e.OriginalSource, this) || !point.Properties.IsLeftButtonPressed || point.Properties.IsEraser)
        {
            return;
        }

        CapturePointer(e.Pointer);
        _tools?.Down(At(point.Position), KindOf(point.PointerDeviceType), e.Pointer.PointerId, PressureOf(point));
        Pressed?.Invoke();
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!e.Pointer.IsInContact || _tools is not { } tools)
        {
            return;
        }

        // Windows tells of a movement once for each frame. A quick curve needs the places between. In which order they come
        // is told in more than one way, so their time decides.
        IEnumerable<PointerPoint> points = tools.Tool == BoardTool.Pen ? e.GetIntermediatePoints(this).OrderBy(p => p.Timestamp) : [e.GetCurrentPoint(this)];
        foreach (var point in points)
        {
            tools.Move(At(point.Position), KindOf(point.PointerDeviceType), e.Pointer.PointerId, PressureOf(point));
        }

        e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e) =>
        _tools?.Up(At(e.GetCurrentPoint(this).Position), e.Pointer.PointerId);

    /// <summary>After an orderly end this is told too, and means nothing any more.</summary>
    private void OnLost(object sender, PointerRoutedEventArgs e) => _tools?.Lose(e.Pointer.PointerId);

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        const double notch = 120;
        var (point, keys) = (e.GetCurrentPoint(this), e.KeyModifiers);
        var notches = point.Properties.MouseWheelDelta / notch;
        var isTilted = point.Properties.IsHorizontalMouseWheel;
        _tools?.Wheel(
            At(point.Position), isTilted ? -notches : notches, keys.HasFlag(VirtualKeyModifiers.Control), isTilted || keys.HasFlag(VirtualKeyModifiers.Shift));
        e.Handled = true;
    }

    private void OnKeyInBox(object sender, KeyRoutedEventArgs e)
    {
        // While a word is put together, as with Hindi typed in Latin letters, Enter chooses it.
        if (_composes)
        {
            return;
        }

        var hasShift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down);
        if ((e.Key == VirtualKey.Enter && !hasShift) || e.Key == VirtualKey.Tab)
        {
            _tools?.KeepText();
            e.Handled = true;
        }

        // Esc for the whole text comes through the stage. One that gets here was for a word that was being put together, and
        // it may come when that is over already.
    }

    private void OnView()
    {
        // The drawing thread moves the view too, but not while there is a text box.
        if (_shown is not null)
        {
            DispatcherQueue.TryEnqueue(Place);
        }
    }

    private void Follow()
    {
        var cursor = _tools!.Tool == BoardTool.Pen ? _cross : _arrow;
        if (ProtectedCursor != cursor)
        {
            ProtectedCursor = cursor;
        }

        if (_shown == _tools.Text)
        {
            return;
        }

        _shown = _tools.Text;
        _composes = false;
        if (_shown is { } text)
        {
            _box.Text = text.Typed;
            _box.SelectionStart = _box.Text.Length;
            _ground.Visibility = Visibility.Visible;
            Place();
            UpdateLayout();
            Uncover();
        }
        else
        {
            _ground.Visibility = Visibility.Collapsed;
        }

        TextBoxChanged?.Invoke();
    }

    /// <summary>Exactly over the letters that it stands for.</summary>
    private void Place()
    {
        if (_shown is not { } text || _tools is null)
        {
            return;
        }

        var (at, zoom) = (_tools.View.ToWindow(text.At), _tools.View.Camera.Zoom);
        (_box.FontSize, _box.MaxWidth, _box.MinWidth) = (text.Place.Size * zoom, text.Place.Width * zoom, text.Place.Size * 3 * zoom);
        SetLeft(_ground, at.X - Beside);
        SetTop(_ground, at.Y - Above);
    }

    /// <summary>Where the cursor is in the text box.</summary>
    private global::Windows.Foundation.Rect Caret()
    {
        var (letters, at) = (_box.Text, _box.SelectionStart + _box.SelectionLength);
        if (letters.Length == 0)
        {
            return default;
        }

        if (at < letters.Length)
        {
            return _box.GetRectFromCharacterIndex(at, trailingEdge: false);
        }

        // Behind the last letter. When that ends a line, the cursor is in the next one already.
        var last = _box.GetRectFromCharacterIndex(letters.Length - 1, trailingEdge: true);
        if (letters[^1] is '\r' or '\n')
        {
            (last.X, last.Y) = (0, last.Y + last.Height);
        }

        return last;
    }

    private void Uncover()
    {
        if (_shown is not { } text || _tools is not { } tools)
        {
            return;
        }

        // Asked anew, for the box itself follows the board only a moment later.
        var (at, caret) = (tools.View.ToWindow(text.At), Caret());
        tools.Uncover(
            new(at.X - Beside, at.Y - Above, _ground.ActualWidth, _ground.ActualHeight), new(at.X + caret.X, at.Y + caret.Y, 1, Math.Max(caret.Height, _box.FontSize)));
    }
}
