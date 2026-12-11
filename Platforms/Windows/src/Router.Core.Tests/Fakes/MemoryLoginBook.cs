using Router.Core.Logins;

namespace Router.Core.Tests.Fakes;

internal sealed class MemoryLoginBook : ILoginBook
{
    private readonly Dictionary<LoginScope, string> logins = [];

    public bool FailWrites { get; set; }

    public string? Find(LoginScope scope) => logins.GetValueOrDefault(scope);

    public void Remember(LoginScope scope, string username)
    {
        if (FailWrites)
        {
            throw new IOException("disk full");
        }

        logins[scope] = username;
    }
}
