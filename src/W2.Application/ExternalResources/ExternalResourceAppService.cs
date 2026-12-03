using Google.Apis.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using W2.Identity;
using W2.Mezon;
using W2.Utils;
using W2.WorkflowDefinitions;

namespace W2.ExternalResources
{
    /// <summary>
    /// Public HTTP API: /api/app/external-resource/*.
    /// Requires an authenticated user (except login endpoints) and only returns
    /// minimal DTOs. Internal code must use <see cref="IExternalResourceService"/>.
    /// </summary>
    [Authorize]
    public class ExternalResourceAppService : W2AppService, IExternalResourceAppService
    {
        private const string ReleaseCacheKey = "GithubReleaseContent";

        private readonly IConfiguration _configuration;
        private readonly HttpClient _httpClient;
        private readonly IdentityUserManager _userManager;
        private readonly SimpleGuidGenerator _simpleGuidGenerator;
        private readonly IExternalResourceService _externalResourceService;
        private readonly ITimesheetClientApi _timesheetClient;
        private readonly IDistributedCache<ReleaseCacheItem> _releaseCache;
        private readonly IRepository<W2CustomIdentityUser, Guid> _userRepository;
        private readonly ILogger<ExternalResourceAppService> _logger;

        public ExternalResourceAppService(
            HttpClient httpClient,
            IExternalResourceService externalResourceService,
            ITimesheetClientApi timesheetClient,
            IDistributedCache<ReleaseCacheItem> releaseCache,
            IConfiguration configuration,
            IdentityUserManager userManager,
            ILogger<ExternalResourceAppService> logger,
            IRepository<W2CustomIdentityUser, Guid> userRepository
            )
        {
            _httpClient = httpClient;
            _externalResourceService = externalResourceService;
            _timesheetClient = timesheetClient;
            _releaseCache = releaseCache;
            _configuration = configuration;
            _userManager = userManager;
            _simpleGuidGenerator = SimpleGuidGenerator.Instance;
            _userRepository = userRepository;
            _logger = logger;
        }

        // GET /api/app/external-resource/users-info
        public async Task<List<UserLookupDto>> GetAllUsersInfoAsync()
        {
            var users = await _externalResourceService.GetAllUsersInfoAsync();
            return users
                .Select(x => new UserLookupDto { Name = x.Name, Email = x.Email })
                .ToList();
        }

        // GET /api/app/external-resource/github-release-content
        public async Task<List<ReleaseDto>> GetGithubReleaseContentAsync()
        {
            var cached = await _releaseCache.GetOrAddAsync(
                ReleaseCacheKey,
                async () => await GetGithubReleaseContentFromApiAsync(),
                () => new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
                }
            );
            return cached.ToList();
        }

        // GET /api/app/external-resource/current-user-projects?email=
        public async Task<List<ProjectDto>> GetCurrentUserProjectsAsync(string email)
        {
            var targetEmail = await ResolveTargetEmailAsync(email);
            var projects = await _externalResourceService.GetUserProjectsFromApiAsync(targetEmail);
            return projects
                .Select(x => new ProjectDto { Code = x.Code, Name = x.Name })
                .ToList();
        }

        // GET /api/app/external-resource/of-office
        public async Task<List<OfficeDto>> GetListOfOfficeAsync()
        {
            var offices = await _externalResourceService.GetListOfOfficeAsync();
            return offices
                .Select(x => new OfficeDto { Code = x.Code, DisplayName = x.DisplayName })
                .ToList();
        }

        // GET /api/app/external-resource/current-user-working-project?email=
        public async Task<ProjectDto> GetCurrentUserWorkingProjectAsync(string email)
        {
            var targetEmail = await ResolveTargetEmailAsync(email);
            var project = await _externalResourceService.GetUserWorkingProjectAsync(targetEmail);
            return project == null ? null : new ProjectDto { Code = project.Code, Name = project.Name };
        }

        // GET /api/app/external-resource/user-info-by-email?userEmail=
        public async Task<UserBasicInfoDto> GetUserInfoByEmailAsync(string userEmail)
        {
            var targetEmail = await ResolveTargetEmailAsync(userEmail);
            var info = await _externalResourceService.GetUserInfoByEmailAsync(targetEmail);
            if (info == null)
            {
                return null;
            }

            return new UserBasicInfoDto
            {
                Email = info.Email,
                FullName = info.FullName,
                Branch = info.Branch
            };
        }

        /// <summary>
        /// Defaults to the current user. Another user's email is allowed (UI "Staff" field:
        /// create a request on behalf of a colleague) but only if it is a known company user,
        /// so this API cannot be used as an open proxy to Timesheet/Project.
        /// </summary>
        private async Task<string> ResolveTargetEmailAsync(string email)
        {
            var currentEmail = CurrentUser.Email;
            if (string.IsNullOrWhiteSpace(email) ||
                string.Equals(email.Trim(), currentEmail, StringComparison.OrdinalIgnoreCase))
            {
                return currentEmail;
            }

            var targetEmail = email.Trim();
            var users = await _externalResourceService.GetAllUsersInfoAsync();
            if (!users.Any(u => string.Equals(u.Email, targetEmail, StringComparison.OrdinalIgnoreCase)))
            {
                throw new UserFriendlyException("User not found.");
            }

            return targetEmail;
        }

        private async Task<ReleaseCacheItem> GetGithubReleaseContentFromApiAsync()
        {
            var urls = new[]
            {
                "https://api.github.com/repos/ncc-erp/ncc-erp-workflow-w2-ui/releases",
                "https://api.github.com/repos/ncc-erp/ncc-erp-workflow-w2/releases"
            };

            var allReleases = new ReleaseCacheItem();

            foreach (var url in urls)
            {
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "HttpClient");
                request.Headers.Remove("RequestVerificationToken");

                var response = await _httpClient.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"Failed to get releases from {url}: {response.StatusCode}");
                }

                var responseContent = await response.Content.ReadAsStringAsync();

                var releases = JsonConvert.DeserializeObject<List<ReleaseContent>>(responseContent);
                if (releases != null)
                {
                    allReleases.AddRange(releases.Select(r => new ReleaseDto
                    {
                        tag_name = r.tag_name,
                        name = r.name,
                        body = r.body,
                        published_at = r.published_at,
                        html_url = r.html_url
                    }));
                }
            }

            return allReleases;
        }

        // google login
        private async Task<GoogleJsonWebSignature.Payload> VerifyGoogleToken(ExternalAuthDto externalAuth)
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings()
            {
                Audience = new List<string>() { _configuration["Authentication:Google:ClientId"] }
            };
            var payload = await GoogleJsonWebSignature.ValidateAsync(externalAuth.IdToken, settings);
            return payload;
        }

        public Task<List<InputDefinitionTypeItemDto>> GetWorkflowInputDefinitionPropertyTypes()
        { // Todo: get from db all list support
            var enumValues = Enum.GetValues(typeof(WorkflowInputDefinitionProperyType))
                                 .Cast<WorkflowInputDefinitionProperyType>()
                                 .Select(e => new InputDefinitionTypeItemDto
                                 {
                                     Value = e.ToString(),
                                     Label = e.ToString()
                                 })
                                 .ToList();

            return Task.FromResult(enumValues);
        }

        [AllowAnonymous]
        public async Task<ExternalAuthUser> ExternalLogin(ExternalAuthDto externalAuth)
        {
            var payload = await this.VerifyGoogleToken(externalAuth);
            // verify @ncc.asia email
            if (!payload.Email.Contains("@ncc.asia"))
            {
                throw new UserFriendlyException("Invalid Email @ncc.asia.");
            }
            if (payload == null)
                throw new UserFriendlyException("Invalid External Authentication.");
            var info = new UserLoginInfo(externalAuth.Provider, payload.Subject, externalAuth.Provider);
            var user = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            if (user != null && !user.IsActive)
            {
                throw new UserFriendlyException("User is disabled!");
            }
            if (user == null)
            {
                user = await _userManager.FindByEmailAsync(payload.Email);
                if (user == null)
                {
                    user = new W2CustomIdentityUser(_simpleGuidGenerator.Create(), payload.Email, payload.Email);
                    user.Name = payload.Name;
                    await _userManager.CreateAsync(user);
                    //prepare and send an email for the email confirmation
                    await _userManager.AddToRoleAsync(user, RoleNames.DefaultUser);
                    await _userManager.AddDefaultRolesAsync(user);
                }
                else
                {
                    await _userManager.AddLoginAsync(user, info);
                }
                await _userManager.UpdateAsync(user);
            }
            if (user == null)
                throw new UserFriendlyException("Invalid External Authentication.");
            // user 
            var query = await _userRepository.GetQueryableAsync();
            var userTemp = await query
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                .Where(u => u.Id == user.Id)
                .FirstOrDefaultAsync();
            ////check for the Locked out account
            //var issuer = _configuration["Jwt:Issuer"];
            //var audience = _configuration["Jwt:Audience"];
            //var key = Encoding.ASCII.GetBytes(_configuration["Jwt:Key"]);

            //var rolenames = await _userManager.GetRolesAsync(user);
            //DateTimeOffset now = (DateTimeOffset)DateTime.UtcNow;  // using System;

            //var tokenDescriptor = new SecurityTokenDescriptor
            //{
            //    Subject = new ClaimsIdentity(new[]
            //    {
            //        new Claim(AbpClaimTypes.UserId, user.Id.ToString()),
            //        new Claim(AbpClaimTypes.UserName, user.UserName),
            //        new Claim(AbpClaimTypes.Email, user.Email),
            //        new Claim(AbpClaimTypes.Name, user.Name),
            //        new Claim(AbpClaimTypes.Role, rolenames.FirstOrDefault()),
            //        new Claim(JwtRegisteredClaimNames.GivenName, user.Name),
            //        new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            //        new Claim(JwtRegisteredClaimNames.UniqueName, user.Email),
            //        new Claim(JwtRegisteredClaimNames.AuthTime, now.ToUnixTimeSeconds().ToString()),
            //     }),
            //    Expires = DateTime.UtcNow.AddMinutes(30),
            //    Issuer = issuer,
            //    Audience = audience,
            //    SigningCredentials = new SigningCredentials
            //   (new SymmetricSecurityKey(key),
            //   SecurityAlgorithms.HmacSha512Signature)
            //};

            //var tokenHandler = new JwtSecurityTokenHandler();
            //var token = tokenHandler.CreateToken(tokenDescriptor);
            //var stringToken = tokenHandler.WriteToken(token);
            var stringToken = Utils.JwtHelper.GenerateJwtTokenForUser(userTemp, _configuration);
            return new ExternalAuthUser
            {
                Token = stringToken
            };
        }

        [AllowAnonymous]
        public string MezonAuthUrl()
        {
            var host = $@"{_configuration["Authentication:Mezon:Domain"]}";
            var client_id = $@"{_configuration["Authentication:Mezon:ClientId"]}";
            var redirect_uri = $@"{_configuration["Authentication:Mezon:RedirectUri"]}";
            var state = GenerateBase64State();
            var auth_url = $@"{host}/oauth2/auth?client_id={client_id}&redirect_uri={redirect_uri}&response_type=code&scope=openid offline&state={state}";
            return auth_url;
        }

        [AllowAnonymous]
        public async Task<ExternalAuthUser> MezonLogin(MezonAuthDto mezonAuth)
        {
            try
            {
                var authConfig = _configuration.GetSection("Authentication:Mezon");
                var host = authConfig["Domain"];
                var tokenUrl = $"{host}/oauth2/token";
                var userInfoUrl = $"{host}/userinfo";

                var tokenResponse = await GetMezonAccessTokenAsync(tokenUrl, mezonAuth, authConfig);
                var mezonUserInfo = await GetMezonUserInfoAsync(userInfoUrl, tokenResponse.access_token);
                var mezonUserEmail = !string.IsNullOrEmpty(mezonUserInfo.email) ? mezonUserInfo.email : mezonUserInfo.sub;
                var query = await _userRepository.GetQueryableAsync();


                if (!mezonUserEmail.Contains("@ncc.asia"))
                {
                    var externalUser = await query
                        .Include(u => u.UserRoles)
                        .ThenInclude(ur => ur.Role)
                        .Where(u => u.MezonUserId == mezonUserInfo.user_id)
                        .FirstOrDefaultAsync();

                    if(externalUser == null)
                    {
                        throw new UserFriendlyException("Fail to login with external user");
                    }

                    var externalJwtToken = Utils.JwtHelper.GenerateJwtTokenForUser(externalUser, _configuration);

                    return new ExternalAuthUser { Token = externalJwtToken };
                }


                var existedUser = await _userManager.FindByEmailAsync(mezonUserEmail);
                if (existedUser == null)
                {
                    // Create new user if not exist
                    var response = await _timesheetClient.GetUserInfoByEmailAsync(mezonUserEmail);

                    if (response == null)
                    {
                        throw new UserFriendlyException("User info not found from Timesheet");
                    }

                    var userHrmName = response.Result.FullName;
                    existedUser = new W2CustomIdentityUser(_simpleGuidGenerator.Create(), mezonUserEmail, mezonUserEmail);
                    existedUser.Name = Helper.ConvertVietnameseToUnsign(userHrmName);

                    await _userManager.CreateAsync(existedUser);
                    await _userManager.AddToRoleAsync(existedUser, RoleNames.DefaultUser);
                    await _userManager.AddDefaultRolesAsync(existedUser);
                }

                var finalUser = await query
                    .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                    .Where(u => u.MezonUserId == mezonUserInfo.user_id || u.Email == existedUser.Email)
                    .FirstOrDefaultAsync();

                var jwtToken = Utils.JwtHelper.GenerateJwtTokenForUser(finalUser, _configuration);

                return new ExternalAuthUser { Token = jwtToken };
            }
            catch (UserFriendlyException ex)
            {
                throw ex;
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                throw new UserFriendlyException("Invalid Mezon Authentication.");
            }
        }

        private async Task<MezonOauthTokenResponse> GetMezonAccessTokenAsync(
            string tokenUrl, MezonAuthDto mezonAuth, IConfigurationSection authConfig)
        {
            var bodyData = new Dictionary<string, string>
            {
                { "code", mezonAuth.code },
                { "state", mezonAuth.state },
                { "grant_type", "authorization_code" },
                { "redirect_uri", authConfig["RedirectUri"] },
                { "scope", mezonAuth.scope },
                { "client_id", authConfig["ClientId"] },
                { "client_secret", authConfig["ClientSecret"] }
            };

            var response = await _httpClient.PostAsync(tokenUrl, new FormUrlEncodedContent(bodyData));
            if (!response.IsSuccessStatusCode)
                throw new UserFriendlyException("Invalid Mezon Authentication.");

            var responseContent = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<MezonOauthTokenResponse>(responseContent);
        }

        private async Task<MezonAuthUserDto> GetMezonUserInfoAsync(string userInfoUrl, string accessToken)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, userInfoUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                throw new UserFriendlyException("Failed to get Mezon user info");

            var content = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<MezonAuthUserDto>(content);
        }

        private string GenerateBase64State()
        {
            byte[] randomBytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(randomBytes);
            }
            return Convert.ToBase64String(randomBytes);
        }
    }
}
