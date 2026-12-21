namespace SkeleKit;

/// <summary>
/// Places its children side by side at their natural size and starts a new line when the next
/// child no longer fits, like words in a paragraph.
/// </summary>
public class WrapPanel : Panel
{
	/// <summary>
	/// The gap in points between neighboring children on a line.
	/// </summary>
	public double Spacing
	{
		get;
		set => Set(ref field, value);
	}

	/// <summary>
	/// The gap in points between lines.
	/// </summary>
	public double LineSpacing
	{
		get;
		set => Set(ref field, value);
	}

	/// <summary>
	/// Where each line sits horizontally.
	/// </summary>
	/// <remarks>
	/// <see cref="HorizontalAlignment.Stretch"/> widens the children of every line by an equal share of
	/// the line's leftover space, so each line fills the width.
	/// </remarks>
	public HorizontalAlignment LineAlignment
	{
		get;
		set => Set(ref field, value);
	} = HorizontalAlignment.Start;


	// splits the visible children into lines that fit width, each with its total width and height
	List<(List<View> Children, double Width, double Height)> Lines(
		double width)
	{
		List<(List<View> Children, double Width, double Height)> lines = [];
		List<View> current = [];
		double lineWidth = 0;
		double lineHeight = 0;

		foreach (View child in Children)
		{
			if (!child.IsVisible.Value)
				continue;

			Size desired = child.DesiredSize;
			double next = current.Count == 0 ? desired.Width : lineWidth + Spacing + desired.Width;

			if (current.Count > 0 && next > width)
			{
				lines.Add((current, lineWidth, lineHeight));
				current = [];
				next = desired.Width;
				lineHeight = 0;
			}

			current.Add(child);
			lineWidth = next;
			lineHeight = Math.Max(lineHeight, desired.Height);
		}

		if (current.Count > 0)
			lines.Add((current, lineWidth, lineHeight));

		return lines;
	}


	/// <inheritdoc/>
	protected override Size MeasureOverride(
		Size availableSize)
	{
		Thickness insets = ContentInsets;
		Size inner = availableSize.Deflate(insets);

		foreach (View child in Children)
			child.Measure(new(inner.Width, double.PositiveInfinity));

		List<(List<View> Children, double Width, double Height)> lines = Lines(inner.Width);

		double width = lines.Count == 0 ? 0 : lines.Max(line => line.Width);
		double height = lines.Sum(line => line.Height) + LineSpacing * Math.Max(0, lines.Count - 1);

		if (double.IsFinite(inner.Width))
			width = LineAlignment is HorizontalAlignment.Stretch && lines.Count > 0
				? inner.Width
				: Math.Min(width, inner.Width);

		return new Size(width, height).Inflate(insets);
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(
		Size finalSize)
	{
		Thickness insets = ContentInsets;
		Size inner = finalSize.Deflate(insets);

		foreach (View child in Children)
		{
			if (!child.IsVisible.Value)
				child.Arrange(new(Point.Zero, Size.Zero));
		}

		double y = insets.Top;

		foreach ((List<View> children, double lineWidth, double lineHeight) in Lines(inner.Width))
		{
			double free = Math.Max(0, inner.Width - lineWidth);
			double grow = LineAlignment is HorizontalAlignment.Stretch ? free / children.Count : 0;
			double x = insets.Left + LineAlignment switch
			{
				HorizontalAlignment.Center => free / 2,
				HorizontalAlignment.End => free,
				_ => 0
			};

			foreach (View child in children)
			{
				Size desired = child.DesiredSize;
				double width = Math.Min(desired.Width + grow, inner.Width);

				child.Arrange(new(x, y + (lineHeight - desired.Height) / 2, width, desired.Height));
				x += width + Spacing;
			}

			y += lineHeight + LineSpacing;
		}

		return finalSize;
	}
}
