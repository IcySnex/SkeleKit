namespace SkeleKit;

/// <summary>
/// How a view moves from its old look to its new one during a transition.
/// </summary>
public enum TransitionStyle
{
	/// <summary>
	/// Fades the old look out while the new one fades in.
	/// </summary>
	CrossDissolve,

	/// <summary>
	/// Flips the view around its vertical axis, left edge first.
	/// </summary>
	FlipFromLeft,

	/// <summary>
	/// Flips the view around its vertical axis, right edge first.
	/// </summary>
	FlipFromRight,

	/// <summary>
	/// Flips the view around its horizontal axis, top edge first.
	/// </summary>
	FlipFromTop,

	/// <summary>
	/// Flips the view around its horizontal axis, bottom edge first.
	/// </summary>
	FlipFromBottom,

	/// <summary>
	/// Curls the old look up like a page.
	/// </summary>
	CurlUp,

	/// <summary>
	/// Curls the new look down like a page.
	/// </summary>
	CurlDown
}
