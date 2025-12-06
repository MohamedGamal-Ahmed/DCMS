namespace DCMS.Application.Interfaces;

/// <summary>
/// Interface for getting the current logged-in user information
/// </summary>
public interface ICurrentUserService
{
    /// <summary>
    /// Username of the currently logged-in user, or "System" if no user is logged in
    /// </summary>
    string CurrentUserName { get; }
    
    /// <summary>
    /// Indicates whether a user is currently logged in
    /// </summary>
    bool IsLoggedIn { get; }
}
