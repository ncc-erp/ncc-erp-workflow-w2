using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using W2.Settings;

namespace W2.ExternalResources
{
    public class ExternalResourceService : IExternalResourceService, ITransientDependency
    {
        private readonly IDistributedCache<AllUserInfoCacheItem> _userInfoCache;
        private readonly IProjectClientApi _projectClient;
        private readonly ITimesheetClientApi _timesheetClient;
        private readonly IRepository<W2Setting, Guid> _settingRepository;
        private readonly IUnitOfWorkManager _unitOfWorkManager;

        public ExternalResourceService(
            IDistributedCache<AllUserInfoCacheItem> userInfoCache,
            IProjectClientApi projectClient,
            ITimesheetClientApi timesheetClient,
            IRepository<W2Setting, Guid> settingRepository,
            IUnitOfWorkManager unitOfWorkManager)
        {
            _userInfoCache = userInfoCache;
            _projectClient = projectClient;
            _timesheetClient = timesheetClient;
            _settingRepository = settingRepository;
            _unitOfWorkManager = unitOfWorkManager;
        }

        public async Task<List<UserInfoCacheItem>> GetAllUsersInfoAsync()
        {
            return await _userInfoCache.GetOrAddAsync(
                AllUserInfoCacheItem.CacheKey,
                async () => await GetAllUsersInfoFromApiAsync()
            );
        }

        public async Task RefreshAllUsersInfoAsync()
        {
            await _userInfoCache.RefreshAsync(AllUserInfoCacheItem.CacheKey);
        }

        public async Task<List<TimesheetProjectItem>> GetUserProjectsFromApiAsync(string email)
        {
            var response = await _timesheetClient.GetUserProjectAsync(email);
            return response.Result != null
                ? response.Result
                    .OrderBy(x => x.Name)
                    .ThenBy(x => x.Code)
                    .ToList()
                : new List<TimesheetProjectItem>();
        }

        public async Task<List<TimesheetProjectItem>> GetUserProjectsWithRolePMAsync(string email)
        {
            var response = await _timesheetClient.GetUserProjectAsync(email);
            return response.Result != null
                ? response.Result
                    .Where(x => x.PM.Any(p => p.EmailAddress == email))
                    .OrderBy(x => x.Name)
                    .ThenBy(x => x.Code)
                    .ToList()
                : new List<TimesheetProjectItem>();
        }

        public async Task<List<OfficeInfo>> GetListOfOfficeAsync()
        {
            // Ensure a fresh UnitOfWork when called from background/Quartz scopes (e.g. Elsa timers)
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            var setting = await _settingRepository.FirstOrDefaultAsync(setting => setting.Code == SettingCodeEnum.DIRECTOR);
            await uow.CompleteAsync();

            var officeInfoList = new List<OfficeInfo>();
            var items = setting?.ValueObject?.items;
            if (items == null)
            {
                return officeInfoList;
            }

            items.ForEach(item =>
            {
                officeInfoList.Add(new OfficeInfo
                {
                    Code = item.code,
                    DisplayName = item.name,
                    HeadOfOfficeEmail = item.email,
                });
            });
            return officeInfoList;
        }

        public async Task<OfficeInfo> GetUserBranchInfoAsync(string email)
        {
            var response = await _timesheetClient.GetUserInfoByEmailAsync(email);
            var officeList = await GetListOfOfficeAsync();
            return officeList.FirstOrDefault(l => l.Code == response.Result.Branch);
        }

        public async Task<ProjectProjectItem> GetUserWorkingProjectAsync(string email)
        {
            var response = await _projectClient.GetUserProjectsAsync(email);
            return response.Result?.FirstOrDefault();
        }

        public async Task<TimesheetUserInfo> GetUserInfoByEmailAsync(string email)
        {
            var response = await _timesheetClient.GetUserInfoByEmailAsync(email);
            return response?.Result;
        }

        private async Task<AllUserInfoCacheItem> GetAllUsersInfoFromApiAsync()
        {
            var response = await _projectClient.GetUsersAsync();
            var users = response.Result != null
                ? response.Result
                    .OrderBy(x => x.Name)
                    .ThenBy(x => x.Email)
                    .ToList()
                : new List<UserInfoCacheItem>();

            return new AllUserInfoCacheItem(users);
        }
    }
}
