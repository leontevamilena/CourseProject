namespace Lakmus.App.Services;

public class Session : ISession
{
    public UserDto? CurrentUser { get; private set; }
    public bool IsAuthenticated => CurrentUser is not null;
    public bool IsInRole(string role) => CurrentUser?.Role == role;
    public event Action? Changed;

    public void SignIn(UserDto user)
    {
        CurrentUser = user;
        Changed?.Invoke();
    }

    public void SignOut()
    {
        CurrentUser = null;
        Changed?.Invoke();
    }
}
