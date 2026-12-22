using System.Windows.Input;

namespace SkeleKit;

internal static class MenuActionExtensions
{
	/// <summary>
	/// Creates the native menu action, invoking the command with <paramref name="parameter"/>.
	/// </summary>
	internal static UIAction ToNative(
		this MenuAction entry,
		object? parameter)
	{
		UIAction action = UIAction.Create(
			entry.Text,
			entry.Icon?.ResolveLocal(),
			null,
			_ =>
			{
				if (entry.Command is ICommand command && command.CanExecute(parameter))
					command.Execute(parameter);
			});

		if (OperatingSystem.IsIOSVersionAtLeast(16))
			action.Subtitle = entry.Subtitle;

		if (entry.IsDestructive)
			action.Attributes = UIMenuElementAttributes.Destructive;

		if (entry.IsChecked)
			action.State = UIMenuElementState.On;

		return action;
	}

	/// <summary>
	/// Creates the native menu actions, each invoking its command with its own parameter.
	/// </summary>
	internal static UIAction[] ToNative(
		this IEnumerable<MenuAction> entries) =>
		[.. entries.Select(entry => entry.ToNative(entry.CommandParameter))];
}
