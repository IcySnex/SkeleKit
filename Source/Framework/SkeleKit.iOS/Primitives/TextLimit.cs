using System.Globalization;

namespace SkeleKit;

/// <summary>
/// Enforces a maximum text length in user-perceived characters, so an emoji or an accented
/// letter counts as one.
/// </summary>
internal static class TextLimit
{
	internal static int Length(
		string text) =>
		new StringInfo(text).LengthInTextElements;

	internal static string Clamp(
		string text,
		int maximum) =>
		Length(text) <= maximum
			? text
			: new StringInfo(text).SubstringByTextElements(0, maximum);

	internal static void Validate(
		int? maximum)
	{
		if (maximum is <= 0)
			throw new ArgumentOutOfRangeException(nameof(maximum), "A maximum length must be greater than zero.");
	}

	/// <summary>
	/// Decides an edit that replaces <paramref name="range"/> of <paramref name="current"/> with
	/// <paramref name="replacement"/>.
	/// </summary>
	/// <returns>
	/// Null when the edit fits as is; otherwise the text after inserting as much of the replacement
	/// as fits, and where the caret goes. Equal to <paramref name="current"/> when nothing fits.
	/// </returns>
	internal static (string Text, int Caret)? Fit(
		string current,
		NSRange range,
		string replacement,
		int maximum)
	{
		int start = (int)Math.Clamp(range.Location, 0, current.Length);
		int length = (int)Math.Clamp(range.Length, 0, current.Length - start);

		string kept = current.Remove(start, length);
		int room = maximum - Length(kept);

		if (Length(replacement) <= room)
			return null;

		if (room <= 0)
			return (current, -1);

		string fitted = Clamp(replacement, room);
		return (kept.Insert(start, fitted), start + fitted.Length);
	}
}
