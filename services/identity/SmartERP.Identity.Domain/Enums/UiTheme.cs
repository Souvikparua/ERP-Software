namespace SmartERP.Identity.Domain.Enums;

/// <summary>
/// The user's theme preference.
/// </summary>
/// <remarks>
/// <see cref="System"/> is the default and is not the same as <see cref="Light"/>. It means "follow
/// <c>prefers-color-scheme</c>", so a user whose OS switches to dark at sunset gets a dark ERP without
/// having chosen one. Collapsing it to Light on the server would make that impossible to express.
/// </remarks>
public enum UiTheme
{
    System = 0,
    Light = 1,
    Dark = 2
}
