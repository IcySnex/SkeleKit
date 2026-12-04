using SkeleKit.Gallery.Models;

namespace SkeleKit.Gallery.Views.Cells;

internal sealed class TopicCell : ItemView<GalleryTopic>
{
	readonly Border iconBackground;
	readonly Image icon;


	public TopicCell(
		bool showsArea = false)
	{
		icon = new()
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};

		iconBackground = new()
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Width = 38,
			Height = 38,
			CornerRadius = 10,
			Child = icon
		};

		Content = new Grid
		{
			Padding = new(16, 11),
			ColumnSpacing = 12,

			Columns =
			{
				40,
				GridLength.Star,
				16
			},

			Children =
			{
				iconBackground.Column(0),

				new StackPanel
				{
					VerticalAlignment = VerticalAlignment.Center,
					Spacing = 2,

					Children =
					{
						new Label
						{
							Text = Bind(topic => topic.Title),
							TextStyle = TextStyle.Body,
							FontWeight = FontWeight.Medium
						},

						new Label
						{
							Text = showsArea
								? Bind(topic => topic.SearchSummary)
								: Bind(topic => topic.Summary),
							TextStyle = TextStyle.Footnote,
							TextColor = Colors.SecondaryLabel,
							MaxLines = 2
						}
					}
				}.Column(1),

				new Image
				{
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center,
					Source = ImageSource.Symbol("chevron.right", size: 12, weight: FontWeight.Semibold),
					Tint = Colors.TertiaryLabel
				}.Column(2)
			}
		};
	}


	static ImageSource Icon(
		string symbol) =>
		ImageSource.Symbol(symbol, size: 19, weight: FontWeight.Semibold);

	protected override void OnItemChanged(
		GalleryTopic item)
	{
		icon.Source = item.FallbackSymbol is string fallback
			? Icon(item.Symbol).Or(Icon(fallback))
			: Icon(item.Symbol);
		icon.Tint = item.Accent;
		iconBackground.Background = item.Accent.WithAlpha(0.14);
	}
}
