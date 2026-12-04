namespace Esolang.Funge;

/// <summary>
/// Provides access to the current instruction pointer's standard Funge-98 execution modes
/// (used by the <c>MODE</c> fingerprint).
/// </summary>
public interface IFungeModeContext
{
    /// <summary>
    /// Gets or sets whether hovermode (<c>H</c>) is active.
    /// When active, cardinal direction instructions (<c>&gt;</c>, <c>&lt;</c>, <c>^</c>, <c>v</c>, <c>h</c>, <c>l</c>, <c>_</c>, <c>|</c>, <c>m</c>)
    /// add to the instruction pointer's delta rather than replacing it.
    /// </summary>
    bool HoverMode { get; set; }

    /// <summary>
    /// Gets or sets whether invertmode (<c>I</c>) is active.
    /// When active, values pushed onto the TOSS are inserted at the bottom of the stack instead of the top.
    /// </summary>
    bool InvertMode { get; set; }

    /// <summary>
    /// Gets or sets whether queuemode (<c>Q</c>) is active.
    /// When active, values popped from the TOSS are removed from the bottom of the stack instead of the top.
    /// </summary>
    bool QueueMode { get; set; }

    /// <summary>
    /// Gets or sets whether switchmode (<c>S</c>) is active.
    /// When active, executing <c>[</c>, <c>]</c>, <c>{</c>, <c>}</c>, <c>(</c>, or <c>)</c>
    /// replaces the executed cell in funge-space with its matching opposite bracket.
    /// </summary>
    bool SwitchMode { get; set; }
}
