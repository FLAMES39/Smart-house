using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services
{
    public sealed class ResourceProvisioningService : IResourceProvisioningService
    {
        private const string ResourceCreationRightCode = "resourcecreation";
        private const string ProjectSwitchingRightCode = "ProjectSwitching";

        private readonly IAuthenticationService _authenticationService;
        private readonly Addnewresourcerepository _resourceRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly IOnlineUserActionRightsService _rightsService;
        private readonly IProjectContextService _projectContextService;
        private readonly IChildResourceCreationRequestService _childResourceCreationRequestService;

        public ResourceProvisioningService(
            IAuthenticationService authenticationService,
            Addnewresourcerepository resourceRepository,
            ICurrentUserService currentUserService,
            IOnlineUserActionRightsService rightsService,
            IProjectContextService projectContextService,
            IChildResourceCreationRequestService childResourceCreationRequestService)
        {
            _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
            _resourceRepository = resourceRepository ?? throw new ArgumentNullException(nameof(resourceRepository));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
            _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
            _childResourceCreationRequestService = childResourceCreationRequestService ?? throw new ArgumentNullException(nameof(childResourceCreationRequestService));
        }

        public async Task<ResourceProvisioningResult> ProvisionResourceAsync(
            ResourceDetails resource,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(resource);

            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
                throw new InvalidOperationException("You must be logged in before creating a resource.");

            var canCreateResource = await _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceCreationRightCode,
                UserAccessRight.Create,
                cancellationToken);

            if (!canCreateResource)
                throw new InvalidOperationException("You do not have rights to create resources.");

            var scope = await ResolveCreationScopeAsync(
                resource,
                currentUser,
                cancellationToken);

            resource.ParentResourceId = scope.ParentUserId;

            var resourceType = resource.ResourceType?.Trim();

            if (string.IsNullOrWhiteSpace(resourceType))
                throw new InvalidOperationException("Resource type is required.");

            if (string.Equals(resourceType, "Human", StringComparison.OrdinalIgnoreCase))
            {
                if (scope.RequiresApprovalBeforeUserCreation)
                {
                    if (!scope.ParentUserId.HasValue || scope.ParentUserId.Value <= 0)
                        throw new InvalidOperationException("Parent resource could not be resolved.");

                    return await _childResourceCreationRequestService
                        .SubmitHumanChildResourceRequestAsync(
                            resource,
                            scope.ProjectCode,
                            scope.ParentUserId.Value,
                            currentUser.UserId,
                            cancellationToken);
                }

                await ProvisionHumanResourceAsync(
                    resource,
                    scope,
                    cancellationToken);

                return ResourceProvisioningResult.Created(
                    int.Parse(resource.ResourceID.Trim()),
                    "Human resource created successfully.");
            }

            await _resourceRepository.SaveResourceWithScopeAsync(
                resource,
                scope.ProjectCode,
                scope.ParentUserId,
                cancellationToken);

            return ResourceProvisioningResult.Created(
                int.Parse(resource.ResourceID.Trim()),
                "Resource created successfully.");
        }

        private async Task ProvisionHumanResourceAsync(
            ResourceDetails resource,
            ResourceCreationScope scope,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(resource.ResourceID))
                throw new InvalidOperationException("Resource ID is required for a human resource.");

            if (!int.TryParse(resource.ResourceID, out _))
                throw new InvalidOperationException("Human resource ID must be numeric because it links to users.userid and resources.resourceid.");

            if (string.IsNullOrWhiteSpace(resource.ResourceName))
                throw new InvalidOperationException("Full name is required for a human resource.");

            if (string.IsNullOrWhiteSpace(resource.EmailID))
                throw new InvalidOperationException("Email address is required for a human resource.");

            if (string.IsNullOrWhiteSpace(resource.PhoneNumber))
                throw new InvalidOperationException("Phone number is required for a human resource.");

            await _authenticationService.CreateUserAsync(
                new AdminCreateUserRequest
                {
                    UserId = resource.ResourceID.Trim(),
                    FullName = resource.ResourceName.Trim(),
                    Email = resource.EmailID.Trim(),
                    tel = resource.PhoneNumber.Trim(),
                    UserType = string.IsNullOrWhiteSpace(resource.Role)
                        ? "Resource"
                        : resource.Role.Trim(),
                    IsActive = true,
                    RequirePasswordSetup = true,
                    ParentResourceId = scope.ParentUserId
                },
                cancellationToken);

            await _resourceRepository.UpdateProvisionedResourceScopeAsync(
                resource,
                scope.ProjectCode,
                scope.ParentUserId,
                cancellationToken);
        }

        private async Task<ResourceCreationScope> ResolveCreationScopeAsync(
            ResourceDetails resource,
            CurrentUserContext currentUser,
            CancellationToken cancellationToken)
        {
            var canUseProjectContext = await _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ProjectSwitchingRightCode,
                UserAccessRight.View,
                cancellationToken);

            var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

            if (canUseProjectContext &&
                projectContext.HasProject &&
                !projectContext.IsAllProjects)
            {
                return new ResourceCreationScope(
                    projectContext.ProjectId,
                    resource.ParentResourceId,
                    RequiresApprovalBeforeUserCreation: false);
            }

            var currentUserPrimaryKey = await _resourceRepository.GetUserPrimaryKeyByUserIdAsync(
                currentUser.UserId,
                cancellationToken);

            if (!currentUserPrimaryKey.HasValue || currentUserPrimaryKey.Value <= 0)
                throw new InvalidOperationException("The logged-in user could not be linked to a user record.");

            var assignedProjectCode = await _resourceRepository.GetAssignedProjectCodeForResourceAsync(
                currentUser.UserId,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(assignedProjectCode))
                throw new InvalidOperationException("You are not assigned to a project, so you cannot create child resources yet.");

            return new ResourceCreationScope(
                assignedProjectCode.Trim(),
                currentUserPrimaryKey.Value,
                RequiresApprovalBeforeUserCreation: true);
        }

        private sealed record ResourceCreationScope(
            string ProjectCode,
            int? ParentUserId,
            bool RequiresApprovalBeforeUserCreation);
    }
}