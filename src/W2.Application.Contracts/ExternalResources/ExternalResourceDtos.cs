namespace W2.ExternalResources
{
    // Minimal response DTOs for /api/app/external-resource/*.
    // Only expose fields the UI actually needs; never return upstream models
    // (TimesheetUserInfo, TimesheetProjectItem, ReleaseContent, ...) directly.

    public class UserLookupDto
    {
        public string Name { get; set; }
        public string Email { get; set; }
    }

    public class UserBasicInfoDto
    {
        public string Email { get; set; }
        public string FullName { get; set; }
        public string Branch { get; set; }
    }

    public class OfficeDto
    {
        public string Code { get; set; }
        public string DisplayName { get; set; }
    }

    public class ProjectDto
    {
        public string Code { get; set; }
        public string Name { get; set; }
    }

    public class ReleaseDto
    {
        public string tag_name { get; set; }
        public string name { get; set; }
        public string body { get; set; }
        public string published_at { get; set; }
        public string html_url { get; set; }
    }
}
