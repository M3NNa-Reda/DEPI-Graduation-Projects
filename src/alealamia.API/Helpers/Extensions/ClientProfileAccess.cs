using alealamia.Application.DTOs.Projects;
using alealamia.Application.Interfaces.Services;

namespace alealamia.API.Helpers.Extensions
{
    public static class ClientProfileAccess
    {
        /// <summary>
        /// The signed-in client's profile id, taken from the token. Throws UnauthorizedAccessException (403)
        /// when the client has not completed their profile yet.
        /// </summary>
        public static async Task<int> GetClientProfileIdAsync(
            this IClientProfileService service,
            System.Security.Claims.ClaimsPrincipal user)
        {
            var profile = await service.GetClientProfileAsync(user.GetUserId())
                ?? throw new UnauthorizedAccessException("Complete your client profile first.");

            return profile.Id;
        }

        /// <summary>The project when it belongs to this client; otherwise null (never reveal that it exists).</summary>
        public static async Task<ProjectDetailsDto?> GetOwnedProjectAsync(
            this IProjectService projects,
            int projectId,
            int clientProfileId)
        {
            var project = await projects.GetDetailsAsync(projectId);
            return project is not null && project.ClientProfileId == clientProfileId ? project : null;
        }
    }
}
