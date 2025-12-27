using DCMS.Application.Interfaces;

namespace DCMS.Api.Services;

public class RemoteCurrentUserService : ICurrentUserService
{
    public int? CurrentUserId { get; private set; }
    public string CurrentUserName { get; private set; } = "System";
    public string? CurrentUserFullName { get; private set; }
    public string? CurrentUserRole { get; private set; }
    public bool IsLoggedIn => CurrentUserId.HasValue;

    public void SetUser(int id, string username, string fullName, string role)
    {
        CurrentUserId = id;
        CurrentUserName = username;
        CurrentUserFullName = fullName;
        CurrentUserRole = role;
    }

    public void ClearUser()
    {
        CurrentUserId = null;
        CurrentUserName = "System";
        CurrentUserFullName = null;
        CurrentUserRole = null;
    }
}
