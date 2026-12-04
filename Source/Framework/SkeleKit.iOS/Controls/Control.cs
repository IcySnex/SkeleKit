namespace SkeleKit;

/// <summary>
/// Base for native control wrappers: measurement delegates to the control's own SizeThatFits.
/// </summary>
public abstract class Control : View
{
	// native SizeThatFits rejects infinity, so open constraints cap at nfloat.MaxValue
	private protected static CGSize ClampToFinite(
		Size availableSize)
	{
		nfloat width = double.IsFinite(availableSize.Width) ? (nfloat)availableSize.Width : nfloat.MaxValue;
		nfloat height = double.IsFinite(availableSize.Height) ? (nfloat)availableSize.Height : nfloat.MaxValue;

		return new(width, height);
	}


	// controls without a natural extent (sliders, progress bars) echo an open proposal back;
	// laying them out that wide makes UIKit compute NaN positions, so they get no extent of their own
	static double NaturalExtent(
		nfloat fit,
		double available) =>
		!double.IsFinite(available) && (!nfloat.IsFinite(fit) || fit >= nfloat.MaxValue)
			? 0
			: fit;


	/// <inheritdoc/>
	protected override Size MeasureOverride(
		Size availableSize)
	{
		CGSize fit = Native.SizeThatFits(ClampToFinite(availableSize));
		return new(NaturalExtent(fit.Width, availableSize.Width), NaturalExtent(fit.Height, availableSize.Height));
	}
}
