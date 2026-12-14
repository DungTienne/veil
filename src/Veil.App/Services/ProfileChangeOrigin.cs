namespace Veil.App.Services;

/// <summary>Which part of the app made a change to the profile in use.</summary>
public enum ProfileChangeOrigin
{
    /// <summary>The rules screen or any other place where the user edits the profile on purpose.</summary>
    Editor,

    /// <summary>The review screen ("always skip" and its undo). It only touches the allowlist, so a scan stays valid.</summary>
    Review,
}
