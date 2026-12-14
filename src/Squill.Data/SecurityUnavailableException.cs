namespace Squill.Data;

/// <summary>The roles and privileges cannot be read with the rights of the connected login, or the engine has no such catalog.</summary>
/// <param name="messageCode">Localisable message code, for example <c>security.permission</c>.</param>
/// <param name="message">Human-readable explanation, the engine message when there is one.</param>
public sealed class SecurityUnavailableException(string messageCode, string message) : Exception(message)
{
    /// <summary>Gets the message code the UI maps to a localised text.</summary>
    public string MessageCode { get; } = messageCode;
}
