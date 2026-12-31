using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Scenes;

/// <summary>The window a drawing belongs to, and where that window was when the drawing was made.</summary>
public sealed record Anchor(long WindowId, RectD WindowAtDrawing);

/// <summary>One thing drawn.</summary>
/// <param name="AnswerId">Drawings of one answer share this, and are undone together.</param>
/// <param name="Command">What to draw, already in screen pixels rather than pixels of the picture sent to the AI.</param>
public sealed record SceneItem(Guid Id, Guid AnswerId, ScriptCommand Command, Anchor? Anchor);
