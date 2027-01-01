namespace Sarv.Board;

/// <summary>The texts of the board, in the student's language.</summary>
/// <param name="Title">The name of the window in the task switcher.</param>
/// <param name="Close">The name of the close button, for screen readers and as its hint.</param>
/// <param name="Screen">What stands below a kept picture of the screen.</param>
public sealed record BoardWords(string Title, string Close, string Screen);
