namespace SkeleKit;

/// <summary>
/// Whether a sheet shows the grabber at its top edge.
/// </summary>
public enum SheetGrabber
{
	/// <summary>
	/// Shows the grabber when the sheet can be dragged between more than one height.
	/// </summary>
	Automatic,

	/// <summary>
	/// Always shows the grabber.
	/// </summary>
	Visible,

	/// <summary>
	/// Never shows the grabber.
	/// </summary>
	Hidden
}
