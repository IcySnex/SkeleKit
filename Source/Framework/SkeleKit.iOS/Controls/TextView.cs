using System.Collections.Specialized;
using System.Windows.Input;
using ObjCRuntime;
using System.Runtime.Versioning;
using static SkeleKit.TextAlignment;

namespace SkeleKit;

/// <summary>
/// Read-only rich text that can be selected, with tappable <see cref="Link"/> runs.
/// </summary>
public class TextView : Control
{
	sealed class TextItemDelegate : UITextViewDelegate
	{
		readonly TextView? owner;

		public TextItemDelegate(
			TextView owner)
		{
			this.owner = owner;
		}

		// ReSharper disable once UnusedMember.Local
		public TextItemDelegate(
			NativeHandle handle) : base(handle)
		{ }


		[SupportedOSPlatform("ios17.0")]
		public override UIAction? GetPrimaryAction(
			UITextView textView,
			UITextItem textItem,
			UIAction defaultAction) =>
			owner?.PrimaryAction(textItem, defaultAction);

		[SupportedOSPlatform("ios17.0")]
		public override UITextItemMenuConfiguration? GetMenuConfiguration(
			UITextView textView,
			UITextItem textItem,
			UIMenu defaultMenu) =>
			owner?.MenuConfiguration(textItem);

		// text items arrived in iOS 17; earlier versions report link taps as URL interactions.
		// the URL only carries our link index, so it is never opened
		public override bool ShouldInteractWithUrl(
			UITextView textView,
			NSUrl url,
			NSRange characterRange,
			UITextItemInteraction interaction)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(17))
				return true;

			if (interaction is UITextItemInteraction.InvokeDefaultAction
				&& owner?.LinkAt(characterRange) is { Command: ICommand command } link
				&& command.CanExecute(link.CommandParameter))
				command.Execute(link.CommandParameter);

			return false;
		}
	}


	// links matched by range in the delegate
	readonly List<(NSRange range, Link link)> linkRanges = [];

	TextItemDelegate? peer;
	UIAction? heldPrimary;
	UIAction[]? heldMenu;

	bool hooked;


	UITextView Ui => (UITextView)Native;


	/// <summary>
	/// The styled runs to display; a plain string becomes an unstyled run, a <see cref="Link"/> a tappable one.
	/// </summary>
	/// <remarks>
	/// Changes replace the attributed text without animation.<br/>
	/// Live when the list is an <c>ObservableCollection</c>.
	/// </remarks>
	public BindableList<Span> Spans
	{
		get => new(spans);
		set => spansBinding = Register(spansBinding, value.Expression, value.Value, SetSpans);
	}
	IReadOnlyList<Span>? spans;
	Binding<IReadOnlyList<Span>?>? spansBinding;

	/// <summary>
	/// Whether the text can be selected and copied.
	/// </summary>
	/// <remarks>
	/// A <see cref="Link"/> run forces selection on, since UIKit only makes text items tappable while the view is selectable.
	/// </remarks>
	public Bindable<bool> IsSelectable
	{
		get => isSelectable;
		set => isSelectableBinding = Register(isSelectableBinding, value, value => Set(ref isSelectable, value, ApplySelectable, affectsMeasure: false));
	}
	bool isSelectable;
	Binding<bool>? isSelectableBinding;

	/// <summary>
	/// The step of the native type hierarchy the text follows, or null to size it by <see cref="FontSize"/>.
	/// </summary>
	public TextStyle? TextStyle
	{
		get => textStyle;
		set => Set(ref textStyle, value, ApplyText);
	}
	TextStyle? textStyle;

	/// <summary>
	/// Base font size in points, scaled by Dynamic Type and overriding <see cref="TextStyle"/>.
	/// </summary>
	/// <remarks>
	/// NaN falls back to the text style, or 17 points without one.
	/// </remarks>
	public Bindable<double> FontSize
	{
		get => fontSize;
		set => fontSizeBinding = Register(fontSizeBinding, value, value => Set(ref fontSize, value, ApplyText));
	}
	double fontSize = double.NaN;
	Binding<double>? fontSizeBinding;

	/// <summary>
	/// The smallest point size Dynamic Type may produce, or NaN for no lower bound.
	/// </summary>
	public double MinFontSize
	{
		get => minFontSize;
		set => Set(ref minFontSize, value, ApplyText);
	}
	double minFontSize = double.NaN;

	/// <summary>
	/// The largest point size Dynamic Type may produce, or NaN for no upper bound.
	/// </summary>
	/// <remarks>
	/// Set this and <see cref="MinFontSize"/> to the same value for fixed-size text.
	/// </remarks>
	public double MaxFontSize
	{
		get => maxFontSize;
		set => Set(ref maxFontSize, value, ApplyText);
	}
	double maxFontSize = double.NaN;

	/// <summary>
	/// The base font weight the runs build on.
	/// </summary>
	public Bindable<FontWeight> FontWeight
	{
		get => weight;
		set => fontWeightBinding = Register(fontWeightBinding, value, value => Set(ref weight, value, ApplyText));
	}
	FontWeight weight = SkeleKit.FontWeight.Regular;
	Binding<FontWeight>? fontWeightBinding;

	/// <summary>
	/// The base font design: system, rounded, serif or monospaced.
	/// </summary>
	public FontDesign FontDesign
	{
		get => design;
		set => Set(ref design, value, ApplyText);
	}
	FontDesign design = FontDesign.Default;

	/// <summary>
	/// Base text color, or null for the system label color.
	/// </summary>
	public Bindable<Color?> TextColor
	{
		get => textColor;
		set => textColorBinding = Register(textColorBinding, value, value => Set(ref textColor, value, ApplyText, affectsMeasure: false));
	}
	Color? textColor;
	Binding<Color?>? textColorBinding;

	/// <summary>
	/// Color the links paint in, or null for the app tint.
	/// </summary>
	public Bindable<Color?> LinkColor
	{
		get => linkColor;
		set => linkColorBinding = Register(linkColorBinding, value, value => Set(ref linkColor, value, ApplyText, affectsMeasure: false));
	}
	Color? linkColor;
	Binding<Color?>? linkColorBinding;

	/// <summary>
	/// Maximum number of lines, or 0 for unlimited (wraps freely).
	/// </summary>
	public Bindable<int> MaxLines
	{
		get => maxLines;
		set => maxLinesBinding = Register(maxLinesBinding, value, value => Set(ref maxLines, value, ApplyMaxLines));
	}
	int maxLines;
	Binding<int>? maxLinesBinding;

	/// <summary>
	/// Horizontal alignment of the text.
	/// </summary>
	public Bindable<TextAlignment> TextAlignment
	{
		get => textAlignment;
		set => textAlignmentBinding = Register(textAlignmentBinding, value, value => Set(ref textAlignment, value, ApplyText));
	}
	TextAlignment textAlignment = Leading;
	Binding<TextAlignment>? textAlignmentBinding;

	/// <summary>
	/// Extra points between lines.
	/// </summary>
	public double LineSpacing
	{
		get => lineSpacing;
		set => Set(ref lineSpacing, value, ApplyText);
	}
	double lineSpacing;

	/// <summary>
	/// Extra points between characters (negative tightens).
	/// </summary>
	public double LetterSpacing
	{
		get => letterSpacing;
		set => Set(ref letterSpacing, value, ApplyText);
	}
	double letterSpacing;


	void SetSpans(
		IReadOnlyList<Span>? value)
	{
		if (ReferenceEquals(spans, value))
			return;

		if (hooked && spans is INotifyCollectionChanged old)
			old.CollectionChanged -= OnSpansChanged;

		spans = value;

		if (hooked && spans is INotifyCollectionChanged live)
			live.CollectionChanged += OnSpansChanged;

		if (IsRealized)
			ApplyText();

		InvalidateMeasure();
	}

	void HookSpans()
	{
		if (hooked)
			return;

		hooked = true;

		if (spans is INotifyCollectionChanged live)
			live.CollectionChanged += OnSpansChanged;
	}

	void UnhookSpans()
	{
		if (!hooked)
			return;

		if (spans is INotifyCollectionChanged live)
			live.CollectionChanged -= OnSpansChanged;

		hooked = false;
	}

	void OnSpansChanged(
		object? sender,
		NotifyCollectionChangedEventArgs args)
	{
		ApplyText();
		InvalidateMeasure();
	}

	void ApplyText()
	{
		if (!IsRealized)
			return;

		linkRanges.Clear();

		NSMutableParagraphStyle paragraph = BuildParagraph(textAlignment);

		UIColor baseColor = textColor?.ToUIColor() ?? UIColor.Label;
		UIColor link = linkColor?.ToUIColor() ?? EffectiveTint?.ToUIColor() ?? UIColor.Link;

		// links use the view's own link style; per-run colors touch plain runs only
		Ui.WeakLinkTextAttributes = new UIStringAttributes
		{
			ForegroundColor = link,
			UnderlineStyle = NSUnderlineStyle.Single
		}.Dictionary;

		NSMutableAttributedString composed = new();

		foreach (Span span in spans ?? [])
		{
			int start = (int)composed.Length;

			UIStringAttributes attributes = new()
			{
				ParagraphStyle = span.TextAlignment is TextAlignment alignment && alignment != textAlignment
					? BuildParagraph(alignment)
					: paragraph,
				Font = FontFor(span),
				ForegroundColor = span.TextColor?.ToUIColor() ?? baseColor
			};

			if (letterSpacing is not 0)
				attributes.KerningAdjustment = (float)letterSpacing;
			if (span.Underline)
				attributes.UnderlineStyle = NSUnderlineStyle.Single;
			if (span.Strikethrough)
				attributes.StrikethroughStyle = NSUnderlineStyle.Single;

			// the URL just carries our link index, never opens
			if (span is Link tappable)
			{
				attributes.Link = new($"skelekit://link/{linkRanges.Count}");
				linkRanges.Add((new(start, span.Text.Length), tappable));
			}

			composed.Append(new(span.Text, attributes));
		}

		Ui.AttributedText = composed;
		ApplySelectable();
	}

	void ApplySelectable() =>
		Ui.Selectable = isSelectable || linkRanges.Count > 0;

	void ApplyMaxLines()
	{
		Ui.TextContainer.MaximumNumberOfLines = (nuint)maxLines;
		Ui.TextContainer.LineBreakMode = maxLines > 0 ? UILineBreakMode.TailTruncation : UILineBreakMode.WordWrap;
		ApplyText();
	}

	NSMutableParagraphStyle BuildParagraph(
		TextAlignment alignment) =>
		new()
		{
			LineSpacing = (nfloat)lineSpacing,
			Alignment = NativeAlignment(alignment)
		};

	static UITextAlignment NativeAlignment(
		TextAlignment alignment) =>
		alignment switch
		{
			Center => UITextAlignment.Center,
			Trailing => UITextAlignment.Right,
			Justified => UITextAlignment.Justified,
			_ => UITextAlignment.Left
		};

	UIFont FontFor(
		Span span)
	{
		FontWeight w = span.Bold ? SkeleKit.FontWeight.Bold : span.FontWeight ?? weight;
		FontDesign d = span.FontDesign ?? design;
		double size = double.IsNaN(span.FontSize) ? fontSize : span.FontSize;
		TextStyle? style = span.TextStyle ?? textStyle;
		double min = double.IsNaN(span.MinFontSize) ? minFontSize : span.MinFontSize;
		double max = double.IsNaN(span.MaxFontSize) ? maxFontSize : span.MaxFontSize;

		return FontSpec.UsesTextStyle(style, size)
			? Fonts.Preferred(style!.Value, w, d, min, max)
			: Fonts.Scaled(FontSpec.SizeOf(size), w, d, min, max);
	}

	bool HasMinimumFontSize()
	{
		if (!double.IsNaN(minFontSize))
			return true;

		foreach (Span span in spans ?? [])
		{
			if (!double.IsNaN(span.MinFontSize))
				return true;
		}

		return false;
	}

	Link? LinkAt(
		NSRange target)
	{
		foreach ((NSRange range, Link link) in linkRanges)
		{
			if (target.Location >= range.Location && target.Location < range.Location + range.Length)
				return link;
		}

		return null;
	}


	private protected override UIView CreateNative()
	{
		UITextView view = new()
		{
			BackgroundColor = UIColor.Clear,
			Editable = false,
			ScrollEnabled = false,
			Selectable = false,
			TextContainerInset = UIEdgeInsets.Zero,
			AdjustsFontForContentSizeCategory = true
		};

		view.TextContainer.LineFragmentPadding = 0;
		view.ObserveContentSize(this, static owner =>
		{
			if (owner.HasMinimumFontSize())
				owner.ApplyText();
		});

		peer = new(this);
		view.Delegate = peer;

		return view;
	}

	private protected override void ApplyProperties()
	{
		HookSpans();
		ApplyMaxLines();
	}

	private protected override void OnUnrealized() =>
		UnhookSpans();


	internal override void TintChanged()
	{
		if (IsRealized)
			ApplyText();
	}


	[SupportedOSPlatform("ios17.0")]
	internal UIAction? PrimaryAction(
		UITextItem item,
		UIAction fallback)
	{
		if (LinkAt(item.Range) is not { Command: ICommand command } link)
			return fallback;

		heldPrimary = UIAction.Create(_ =>
		{
			if (command.CanExecute(link.CommandParameter))
				command.Execute(link.CommandParameter);
		});

		return heldPrimary;
	}

	[SupportedOSPlatform("ios17.0")]
	internal UITextItemMenuConfiguration? MenuConfiguration(
		UITextItem item)
	{
		if (LinkAt(item.Range) is not { ContextMenu.Count: > 0 } link)
			return null;

		heldMenu = link.ContextMenu.ToNative();

		return UITextItemMenuConfiguration.Create(UIMenu.Create(heldMenu));
	}
}
