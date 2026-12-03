using Elsa.ActivityResults;
using Elsa.Attributes;
using Elsa.Services;
using Elsa.Services.Models;
using Humanizer;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Users;
using W2.ExternalResources;
using W2.Permissions;
using W2.Scripting;

namespace W2.Activities
{
    [Activity(
        DisplayName = "Done task for user", 
        Description = "Done task for user on the workflow.", 
        Category = "Primitives", 
        Outcomes = new string[] { "Done" })]
    public class DoneTask : Activity
    {
        private readonly ICurrentUser _currentUser;
        private readonly IProjectClientApi _projectClientApi;
        private readonly IExternalResourceService _externalResourceService;
        [ActivityInput(Hint = "User's assigned.", SupportedSyntaxes = new string[] { "JavaScript", "Liquid" })]
        public object? User { get; set; }

        public DoneTask(ICurrentUser currentUser,
            IProjectClientApi projectClientApi,
            IExternalResourceService externalResourceService)
        {
            _currentUser = currentUser;
            _projectClientApi = projectClientApi;
            _externalResourceService = externalResourceService;
        }

        protected async override ValueTask<IActivityExecutionResult> OnExecuteAsync(ActivityExecutionContext context)
        {
            // set task done to db
            return Done();
        }
    }
}
