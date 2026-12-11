using Router.Core.Logins;

namespace Router.Core.Tests.Fakes;

internal sealed class MemoryLoginBook : ILoginBook
{
    private readonly Dictionary<LoginScope, string> logins = [];

    public bool FailWrites { get; set; }

    private SavedLogin? latest;

    public string? Find(LoginScope scope) => logins.GetValueOrDefault(scope);

    public SavedLogin? Latest() => latest;

    public void Remember(LoginScope scope, string username)
    {
        if (FailWrites)
        {
            throw new IOException("disk full");
        }

        logins[scope] = username;
        latest = new SavedLogin(scope, username);
    }
}
