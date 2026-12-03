using System.Collections.Generic;
using System.Threading.Tasks;

namespace W2.ExternalResources
{
    /// <summary>
    /// Internal-only access to external resources (Timesheet, Project, settings).
    /// Not exposed as an HTTP API and not subject to authorization, so it can be used
    /// from workflow activities, background jobs and anonymous flows (e.g. Mezon).
    /// Returns the full upstream models - never return these directly from a public API.
    /// </summary>
    public interface IExternalResourceService
    {
        Task<List<UserInfoCacheItem>> GetAllUsersInfoAsync();
        Task RefreshAllUsersInfoAsync();
        Task<List<TimesheetProjectItem>> GetUserProjectsFromApiAsync(string email);
        Task<List<TimesheetProjectItem>> GetUserProjectsWithRolePMAsync(string email);
        Task<List<OfficeInfo>> GetListOfOfficeAsync();
        Task<OfficeInfo> GetUserBranchInfoAsync(string email);
        Task<ProjectProjectItem> GetUserWorkingProjectAsync(string email);
        Task<TimesheetUserInfo> GetUserInfoByEmailAsync(string email);
    }
}
