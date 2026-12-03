using System.Collections.Generic;
using System.Threading.Tasks;

namespace W2.ExternalResources
{
    /// <summary>
    /// Public HTTP API (/api/app/external-resource/*). Returns minimal DTOs only.
    /// For internal use (activities, other services) inject <see cref="IExternalResourceService"/>.
    /// </summary>
    public interface IExternalResourceAppService
    {
        Task<List<UserLookupDto>> GetAllUsersInfoAsync();
        Task<List<ReleaseDto>> GetGithubReleaseContentAsync();
        Task<List<ProjectDto>> GetCurrentUserProjectsAsync(string? email = null);
        Task<List<OfficeDto>> GetListOfOfficeAsync();
        Task<List<InputDefinitionTypeItemDto>> GetWorkflowInputDefinitionPropertyTypes();
        Task<ProjectDto> GetCurrentUserWorkingProjectAsync(string? email = null);
        Task<UserBasicInfoDto> GetUserInfoByEmailAsync(string userEmail);
        Task<ExternalAuthUser> ExternalLogin(ExternalAuthDto externalAuth);
        string MezonAuthUrl();
        Task<ExternalAuthUser> MezonLogin(MezonAuthDto mezonAuth);
    }
}
