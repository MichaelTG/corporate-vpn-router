namespace Router.Core.Logins;

/// <summary>A saved login belongs to one gateway site, its CA pin and its realm.</summary>
public sealed record LoginScope(string Site, string Pin, string Realm);

/// <summary>A login the gateway accepted, with its scope.</summary>
public sealed record SavedLogin(LoginScope Scope, string Username);

/// <summary>Logins remembered after the gateway accepted them. Logins only, never passwords.</summary>
public interface ILoginBook
{
    string? Find(LoginScope scope);

    /// <summary>Saves the login. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> on failure.</summary>
    void Remember(LoginScope scope, string username);

    /// <summary>The login accepted most recently, or null.</summary>
    SavedLogin? Latest();
}
