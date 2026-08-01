using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;
using Syncfusion.Blazor.SplitButtons;

namespace SmartHouse.Pages.Projectinitialization.Resources
{
    public partial class Resources
    {
        private SfGrid<ResourceModel>? ResourcesGrid;
        private SfToast? ToastObj;
        private bool deleteAcknowledged;
        private string deleteConfirmationText = string.Empty;
        private string resourceEditNotes = string.Empty;

        private bool CanConfirmResourceDelete =>
            deleteAcknowledged &&
            string.Equals(deleteConfirmationText?.Trim(), "DELETE", StringComparison.OrdinalIgnoreCase);
        private bool isDialogVisible;
        private bool isDeleteDialogVisible;
        private const string ResourceCreationRightCode = "resourcecreation";
        private const string ResourceTransferRightCode = "resourcetransfer";
        private const string ResourceOffboardingRightCode = "resourceoffboarding";

        private bool _canSubmitTransfer;
        private bool _canSubmitOffboarding;
        private bool _canCreateResource;
        private ResourceModel selectedResource = new();
        private ResourceModel? resourcePendingDelete;

        private List<ResourceModel> allResources = new();
        private List<ResourceModel> resourcemodel = new();
        private bool _hasAccessAll;

        private bool isTransferDialogVisible;
        private bool isOffboardingDialogVisible;
        private bool _isLifecycleSubmitting;

        private ResourceModel? transferResource;
        private int transferResourceId;
        private int transferNewParentUserPrimaryKey;
        private string? transferNewProjectCode;
        private string transferReason = string.Empty;
        private string transferRemarks = string.Empty;

        private List<ResourceLifecycleResourceOption> transferParentOptions = new();
        private List<ResourceLifecycleProjectOption> transferProjectOptions = new();

        private int[] offboardingSelectedResourceIds = Array.Empty<int>();
        private string offboardingReason = string.Empty;
        private string offboardingRemarks = string.Empty;
        private bool offboardingDeactivateLogin = true;

        private List<ResourceLifecycleResourceOption> offboardingResourceOptions = new();
        private readonly List<string> resourceStatusOptions = new()
    {
        "Active Resources",
        "Inactive Resources",
        "All Resources"
    };

        private readonly List<string> resourcestatus = new()
    {
        "Active",
        "Inactive"
    };

        private readonly List<string> resourcetype = new()
    {
        "Human",
        "Material",
        "Financial"
    };

        private readonly List<string> resourceavailability = new()
    {
        "Available",
        "Booked",
        "Onhold"
    };

        private string selectedResourceStatusDisplay = "All Resources";
        private string? selectedResourceStatus = null;
        private string searchText = string.Empty;
        private bool _showResourceDialog;
        private string ToastPosition = "Right";
        private string ScreenHeight = "600px";
        private List<ResourceLifecycleResourceOption> transferResourceOptions = new();
        private string SelectedResourceStatusDisplay
        {
            get => selectedResourceStatusDisplay;
            set
            {
                if (selectedResourceStatusDisplay == value)
                    return;

                selectedResourceStatusDisplay = value;
                _ = ChangeResourceStatusAsync(value);
            }
        }
        private async Task LoadPageRightsAsync()
        {
            var currentUser = await CurrentUserService.GetCurrentUserAsync();

            if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
            {
                _canCreateResource = false;
                return;
            }

            _canCreateResource = await RightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceCreationRightCode,
                UserAccessRight.Create);
        }
        private async Task LoadResourceLifecycleRightsAsync()
        {
            var currentUser = await CurrentUserService.GetCurrentUserAsync();

            if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
            {
                _canSubmitTransfer = false;
                _canSubmitOffboarding = false;
                return;
            }

            _canSubmitTransfer = await RightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceTransferRightCode,
                UserAccessRight.Create);

            _canSubmitOffboarding = await RightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceOffboardingRightCode,
                UserAccessRight.Create);
        }
        private async Task LoadSecurityScopeAsync()
        {
            _hasAccessAll = await SecurityScopeService.CurrentUserHasAccessAllAsync();
        }
        private string GetTransferResourceName()
        {
            return transferResource is null
                ? "No resource selected"
                : $"{DisplayText(transferResource.ResourceName)} ({DisplayText(transferResource.ResourceId)})";
        }

        private string GetTransferProjectText()
        {
            return string.IsNullOrWhiteSpace(transferResource?.ProjectCode)
                ? "-"
                : $"Project {transferResource.ProjectCode}";
        }

        private string GetSelectedTransferParentText()
        {
            if (transferNewParentUserPrimaryKey <= 0)
                return "Keep current parent";

            var selectedParent = transferParentOptions
                .FirstOrDefault(x => x.UserPrimaryKey == transferNewParentUserPrimaryKey);

            return selectedParent is null
                ? "Selected parent"
                : DisplayText(selectedParent.ResourceName);
        }

        private string GetSelectedOffboardingCountText()
        {
            var count = offboardingSelectedResourceIds?
                .Where(x => x > 0)
                .Distinct()
                .Count() ?? 0;

            return count == 1
                ? "1 Selected"
                : $"{count} Selected";
        }

        private string GetOffboardingProjectSummary()
        {
            var selected = GetSelectedOffboardingOptions();

            if (selected.Count == 0)
                return "-";

            var projects = selected
                .Select(x => x.ProjectCode)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (projects.Count == 0)
                return "-";

            if (projects.Count == 1)
                return $"Project {projects[0]}";

            return $"{projects.Count} Projects";
        }

        private string GetOffboardingStatusSummary()
        {
            var selected = GetSelectedOffboardingOptions();

            if (selected.Count == 0)
                return "-";

            var statuses = selected
                .Select(x => x.ResourceStatus)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (statuses.Count == 0)
                return "-";

            if (statuses.Count == 1)
                return statuses[0];

            return "Mixed";
        }

        private string GetLoginAccessSummary()
        {
            return offboardingDeactivateLogin
                ? "Will Revoke"
                : "Will Remain";
        }
        private string CompanyDisplayName => string.IsNullOrWhiteSpace(Branding?.Title)
            ? "SmartMind Limited"
            : Branding.Title.Trim();
        private List<ResourceLifecycleResourceOption> GetSelectedOffboardingOptions()
        {
            var selectedIds = offboardingSelectedResourceIds?
                .Where(x => x > 0)
                .Distinct()
                .ToHashSet() ?? new HashSet<int>();

            if (selectedIds.Count == 0)
                return new List<ResourceLifecycleResourceOption>();

            return offboardingResourceOptions
                .Where(x => selectedIds.Contains(x.ResourceId))
                .ToList();
        }
        private string SearchText
        {
            get => searchText;
            set
            {
                if (searchText == value)
                    return;

                searchText = value ?? string.Empty;
                ApplyClientSideFilters();
            }
        }

        private readonly List<ToastModel> Toast = new()
    {
        new ToastModel
        {
            Title = "Warning!",
            Content = "Fill mandatory fields with correct information.",
            CssClass = "e-toast-warning",
            Icon = "e-warning toast-icons"
        },
        new ToastModel
        {
            Title = "Success!",
            Content = "Resource updated successfully.",
            CssClass = "e-toast-success",
            Icon = "e-success toast-icons"
        },
        new ToastModel
        {
            Title = "Deleted!",
            Content = "Resource deleted successfully.",
            CssClass = "e-toast-success",
            Icon = "e-success toast-icons"
        },
        new ToastModel
        {
            Title = "Error!",
            Content = "An error occurred while processing your request.",
            CssClass = "e-toast-danger",
            Icon = "e-error toast-icons"
        }
    };

        protected override async Task OnInitializedAsync()
        {
            await LoadPageRightsAsync();
            await LoadResourceLifecycleRightsAsync();
            await LoadSecurityScopeAsync();
            await LoadResourcesAsync();
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender)
                return;

            var height = await JS.InvokeAsync<int>("getViewportHeight");
            var adjustedHeight = height - 300;
            ScreenHeight = $"{adjustedHeight}px";
            StateHasChanged();
        }

        private async Task LoadResourcesAsync()
        {
            allResources = (await resourcerepository.GetResourcesAsync(selectedResourceStatus)).ToList();
            ApplyClientSideFilters();
        }

        private void ApplyClientSideFilters()
        {
            IEnumerable<ResourceModel> filtered = allResources;

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var term = searchText.Trim();

                filtered = filtered.Where(r =>
                    (!string.IsNullOrWhiteSpace(r.ResourceId) &&
                     r.ResourceId.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(r.ResourceName) &&
                     r.ResourceName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(r.ResourceType) &&
                     r.ResourceType.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(r.ResourceLocation) &&
                     r.ResourceLocation.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(r.ResourceAvailability) &&
                     r.ResourceAvailability.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(r.ResourceStatus) &&
                     r.ResourceStatus.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            resourcemodel = filtered
                .OrderByDescending(r => string.Equals(r.ResourceStatus, "Active", StringComparison.OrdinalIgnoreCase))
                .ThenBy(r => r.ResourceName)
                .ToList(); StateHasChanged();
        }

        private async Task ChangeResourceStatusAsync(string value)
        {
            selectedResourceStatus = value switch
            {
                "Active Resources" => "Active",
                "Inactive Resources" => "Inactive",
                "All Resources" => null,
                _ => "Active"
            };

            await LoadResourcesAsync();
        }

        private void NavigateToNewResource()
        {
            NavigationManager.NavigateTo("/Newresource");
        }

        private void RowSelectHandler(RowSelectEventArgs<ResourceModel> args)
        {
            selectedResource = args.Data;
            isDialogVisible = false;
        }

        private void OpenEditDialog(ResourceModel resource)
        {
            selectedResource = new ResourceModel
            {
                ResourceId = resource.ResourceId,
                ResourceName = resource.ResourceName,
                ResourceType = resource.ResourceType,
                ResourceLocation = resource.ResourceLocation,
                ResourceCost = resource.ResourceCost,
                ResourceAvailability = resource.ResourceAvailability,
                ResourceStatus = resource.ResourceStatus,
                MaxUnits = resource.MaxUnits
            };

            isDialogVisible = true;
            StateHasChanged();
        }

        private void OpenDeleteDialog(ResourceModel resource)
        {
            resourcePendingDelete = resource;
            deleteAcknowledged = false;
            deleteConfirmationText = string.Empty;
            isDeleteDialogVisible = true;
        }
        private async Task OpenTransferDialogAsync(ResourceModel resource)
        {
            if (!TryGetResourceId(resource, out var resourceId))
            {
                await ShowToastAsync("Invalid Resource", "The selected resource ID is invalid.", "e-toast-warning");
                return;
            }

            try
            {
                transferResource = resource;
                transferResourceId = resourceId;
                transferNewParentUserPrimaryKey = 0;
                transferNewProjectCode = resource.ProjectCode;
                transferReason = string.Empty;
                transferRemarks = string.Empty;

                transferResourceOptions = (await ResourceLifecycleWorkflowService
                    .GetTransferResourceOptionsAsync())
                    .ToList();

                transferParentOptions = (await ResourceLifecycleWorkflowService
                    .GetTransferParentOptionsAsync(resourceId))
                    .ToList();

                transferParentOptions.Insert(0, new ResourceLifecycleResourceOption
                {
                    ResourceId = 0,
                    UserPrimaryKey = 0,
                    ResourceName = "Keep current parent",
                    ProjectCode = resource.ProjectCode,
                    ResourceStatus = resource.ResourceStatus
                });

                transferProjectOptions = (await ResourceLifecycleWorkflowService
                    .GetTransferProjectOptionsAsync(resourceId))
                    .ToList();

                isTransferDialogVisible = true;
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Transfer Failed", ex.Message, "e-toast-danger");
            }
        }
        private void CloseTransferDialog()
        {
            isTransferDialogVisible = false;
            transferResource = null;
            transferResourceId = 0;
            transferNewParentUserPrimaryKey = 0;
            transferNewProjectCode = null;
            transferReason = string.Empty;
            transferRemarks = string.Empty;
            transferResourceOptions.Clear();
            transferParentOptions.Clear();
            transferProjectOptions.Clear();
        }
        private async Task OnTransferResourceChangedAsync(
            Syncfusion.Blazor.DropDowns.ChangeEventArgs<int, ResourceLifecycleResourceOption> args)
        {
            if (args.Value <= 0)
                return;

            var selectedOption = transferResourceOptions
                .FirstOrDefault(x => x.ResourceId == args.Value);

            transferResourceId = args.Value;

            transferResource = new ResourceModel
            {
                ResourceId = selectedOption?.ResourceId.ToString() ?? args.Value.ToString(),
                ResourceName = selectedOption?.ResourceName ?? string.Empty,
                ResourceType = selectedOption?.ResourceType ?? string.Empty,
                ProjectCode = selectedOption?.ProjectCode ?? string.Empty,
                ResourceStatus = selectedOption?.ResourceStatus ?? string.Empty
            };

            transferNewParentUserPrimaryKey = 0;
            transferNewProjectCode = transferResource.ProjectCode;

            transferParentOptions = (await ResourceLifecycleWorkflowService
                .GetTransferParentOptionsAsync(args.Value))
                .ToList();

            transferParentOptions.Insert(0, new ResourceLifecycleResourceOption
            {
                ResourceId = 0,
                UserPrimaryKey = 0,
                ResourceName = "Keep current parent",
                ProjectCode = transferResource.ProjectCode,
                ResourceStatus = transferResource.ResourceStatus
            });

            transferProjectOptions = (await ResourceLifecycleWorkflowService
                .GetTransferProjectOptionsAsync(args.Value))
                .ToList();
        }
        private async Task SubmitTransferRequestAsync()
        {
            if (_isLifecycleSubmitting)
                return;

            if (transferResourceId <= 0)
            {
                await ShowToastAsync("Validation", "Select a valid resource to transfer.", "e-toast-warning");
                return;
            }

            var submittedNewProjectCode = _hasAccessAll
                ? transferNewProjectCode
                : null;

            var currentProjectCode = transferResource?.ProjectCode;

            var hasParentChange = transferNewParentUserPrimaryKey > 0;

            var hasProjectChange =
                _hasAccessAll &&
                !string.IsNullOrWhiteSpace(submittedNewProjectCode) &&
                !string.Equals(submittedNewProjectCode, currentProjectCode, StringComparison.OrdinalIgnoreCase);

            if (!hasParentChange && !hasProjectChange)
            {
                await ShowToastAsync(
                    "Validation",
                    "Select a new parent or a different project before submitting the transfer.",
                    "e-toast-warning");

                return;
            }
            if (string.IsNullOrWhiteSpace(transferReason))
            {
                await ShowToastAsync("Validation", "Transfer reason is required.", "e-toast-warning");
                return;
            }

            try
            {
                _isLifecycleSubmitting = true;

                var result = await ResourceLifecycleWorkflowService.SubmitTransferAsync(
                    new ResourceTransferSubmitRequest
                    {
                        ResourceId = transferResourceId,
                        NewParentResourceId = transferNewParentUserPrimaryKey <= 0
                            ? null
                            : transferNewParentUserPrimaryKey,
                        NewProjectCode = submittedNewProjectCode,
                        Reason = transferReason.Trim(),
                        Remarks = transferRemarks?.Trim()
                    });

                if (!result.Succeeded)
                {
                    await ShowToastAsync("Transfer Not Submitted", result.Message, "e-toast-warning");
                    return;
                }

                await ShowToastAsync("Transfer Submitted", result.Message, "e-toast-success");

                CloseTransferDialog();
                await LoadResourcesAsync();
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Transfer Failed", ex.Message, "e-toast-danger");
            }
            finally
            {
                _isLifecycleSubmitting = false;
            }
        }

        private async Task OpenOffboardingDialogAsync(ResourceModel resource)
        {
            if (!TryGetResourceId(resource, out var resourceId))
            {
                await ShowToastAsync("Invalid Resource", "The selected resource ID is invalid.", "e-toast-warning");
                return;
            }

            try
            {
                offboardingResourceOptions = (await ResourceLifecycleWorkflowService
                    .GetOffboardingResourceOptionsAsync())
                    .ToList();

                offboardingSelectedResourceIds = offboardingResourceOptions
                    .Any(x => x.ResourceId == resourceId)
                        ? new[] { resourceId }
                        : Array.Empty<int>();

                offboardingReason = string.Empty;
                offboardingRemarks = string.Empty;
                offboardingDeactivateLogin = true;

                isOffboardingDialogVisible = true;
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Deactivate Failed", ex.Message, "e-toast-danger");
            }
        }

        private void CloseOffboardingDialog()
        {
            isOffboardingDialogVisible = false;
            offboardingSelectedResourceIds = Array.Empty<int>();
            offboardingReason = string.Empty;
            offboardingRemarks = string.Empty;
            offboardingDeactivateLogin = true;
            offboardingResourceOptions.Clear();
        }

        private async Task SubmitOffboardingRequestAsync()
        {
            if (_isLifecycleSubmitting)
                return;

            var selectedIds = offboardingSelectedResourceIds
                .Where(x => x > 0)
                .Distinct()
                .ToList();

            if (selectedIds.Count == 0)
            {
                await ShowToastAsync("Validation", "Select at least one resource to deactivate.", "e-toast-warning");
                return;
            }

            if (string.IsNullOrWhiteSpace(offboardingReason))
            {
                await ShowToastAsync("Validation", "Offboarding reason is required.", "e-toast-warning");
                return;
            }

            try
            {
                _isLifecycleSubmitting = true;

                var submitted = 0;
                var failedMessages = new List<string>();

                foreach (var resourceId in selectedIds)
                {
                    var result = await ResourceLifecycleWorkflowService.SubmitOffboardingAsync(
                        new ResourceOffboardingSubmitRequest
                        {
                            ResourceId = resourceId,
                            Reason = offboardingReason.Trim(),
                            Remarks = offboardingRemarks?.Trim(),
                            DeactivateLogin = offboardingDeactivateLogin
                        });

                    if (result.Succeeded)
                    {
                        submitted++;
                    }
                    else
                    {
                        failedMessages.Add($"Resource {resourceId}: {result.Message}");
                    }
                }

                if (submitted > 0)
                {
                    await ShowToastAsync(
                        "Deactivation Submitted",
                        $"{submitted} offboarding request(s) submitted successfully.",
                        "e-toast-success");
                }

                if (failedMessages.Count > 0)
                {
                    await ShowToastAsync(
                        "Some Requests Failed",
                        string.Join(" | ", failedMessages),
                        "e-toast-warning");
                }

                CloseOffboardingDialog();
                await LoadResourcesAsync();
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Deactivate Failed", ex.Message, "e-toast-danger");
            }
            finally
            {
                _isLifecycleSubmitting = false;
            }
        }

        private static bool TryGetResourceId(ResourceModel resource, out int resourceId)
        {
            resourceId = 0;

            if (resource is null || string.IsNullOrWhiteSpace(resource.ResourceId))
                return false;

            return int.TryParse(resource.ResourceId.Trim(), out resourceId);
        }

        private static bool IsOffboarded(string? status)
        {
            return string.Equals(status?.Trim(), "Offboarded", StringComparison.OrdinalIgnoreCase);
        }

        private static string DisplayText(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? "-"
                : value.Trim();
        }

        private async Task ShowToastAsync(string title, string content, string cssClass)
        {
            if (ToastObj is null)
                return;

            await ToastObj.ShowAsync(new ToastModel
            {
                Title = title,
                Content = content,
                CssClass = cssClass,
                Icon = cssClass.Contains("success", StringComparison.OrdinalIgnoreCase)
                    ? "e-success toast-icons"
                    : cssClass.Contains("warning", StringComparison.OrdinalIgnoreCase)
                        ? "e-warning toast-icons"
                        : "e-error toast-icons"
            });
        }
        private void CloseDeleteDialog()
        {
            isDeleteDialogVisible = false;
            resourcePendingDelete = null;
            deleteAcknowledged = false;
            deleteConfirmationText = string.Empty;
        }

        private async Task ConfirmDeleteAsync()
        {
            if (!CanConfirmResourceDelete || resourcePendingDelete is null)
                return;
            if (resourcePendingDelete is null ||
                string.IsNullOrWhiteSpace(resourcePendingDelete.ResourceId))
            {
                return;
            }

            try
            {
                await resourcerepository.DeleteResourceAsync(resourcePendingDelete.ResourceId);

                CloseDeleteDialog();

                if (ToastObj is not null)
                    await ToastObj.ShowAsync(Toast[2]);

                await LoadResourcesAsync();
            }
            catch
            {
                if (ToastObj is not null)
                    await ToastObj.ShowAsync(Toast[3]);
            }
        }

        private async Task OnDialogSave()
        {
            if (string.IsNullOrWhiteSpace(selectedResource.ResourceName) ||
                string.IsNullOrWhiteSpace(selectedResource.ResourceType) ||
                string.IsNullOrWhiteSpace(selectedResource.ResourceStatus) ||
                string.IsNullOrWhiteSpace(selectedResource.ResourceAvailability))
            {
                if (ToastObj is not null)
                    await ToastObj.ShowAsync(Toast[0]);

                return;
            }

            try
            {
                await resourcerepository.UpdateResourceAsync(selectedResource);

                if (ToastObj is not null)
                    await ToastObj.ShowAsync(Toast[1]);

                isDialogVisible = false;
                await LoadResourcesAsync();
            }
            catch
            {
                if (ToastObj is not null)
                    await ToastObj.ShowAsync(Toast[3]);
            }
        }
        private async Task OnResourceActionSelected(MenuEventArgs args)
        {
            var selectedText = args.Item?.Text?.Trim();

            if (string.IsNullOrWhiteSpace(selectedText))
                return;

            if (string.Equals(selectedText, "Transfer Resource", StringComparison.OrdinalIgnoreCase))
            {
                await OpenTransferDialogFromToolbarAsync();
                return;
            }

            if (string.Equals(selectedText, "Deactivate Resource", StringComparison.OrdinalIgnoreCase))
            {
                await OpenOffboardingDialogFromToolbarAsync();
                return;
            }
        }
        private async Task OpenTransferDialogFromToolbarAsync()
        {
            try
            {
                transferResourceOptions = (await ResourceLifecycleWorkflowService
                    .GetTransferResourceOptionsAsync())
                    .ToList();

                if (transferResourceOptions.Count == 0)
                {
                    await ShowToastAsync(
                        "No Resources",
                        "There are no resources available for transfer in your scope.",
                        "e-toast-warning");

                    return;
                }

                transferResource = null;
                transferResourceId = 0;
                transferNewParentUserPrimaryKey = 0;
                transferNewProjectCode = null;
                transferReason = string.Empty;
                transferRemarks = string.Empty;

                transferParentOptions.Clear();
                transferProjectOptions.Clear();

                isTransferDialogVisible = true;
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Transfer Failed", ex.Message, "e-toast-danger");
            }
        }

        private async Task OpenOffboardingDialogFromToolbarAsync()
        {
            try
            {
                offboardingResourceOptions = (await ResourceLifecycleWorkflowService
                    .GetOffboardingResourceOptionsAsync())
                    .ToList();

                if (offboardingResourceOptions.Count == 0)
                {
                    await ShowToastAsync(
                        "No Resources",
                        "There are no resources available for deactivation in your scope.",
                        "e-toast-warning");

                    return;
                }

                offboardingSelectedResourceIds = Array.Empty<int>();
                offboardingReason = string.Empty;
                offboardingRemarks = string.Empty;
                offboardingDeactivateLogin = true;

                isOffboardingDialogVisible = true;
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Deactivate Failed", ex.Message, "e-toast-danger");
            }
        }
        private async Task OnDialogCancel()
        {
            isDialogVisible = false;
            await LoadResourcesAsync();
        }

        private async Task OnDialogClose()
        {
            isDialogVisible = false;
            await LoadResourcesAsync();
        }

        private string GetAvailabilityChipClass(string? availability) => availability switch
        {
            "Available" => "resource-chip resource-available",
            "Booked" => "resource-chip resource-booked",
            "Onhold" => "resource-chip resource-onhold",
            _ => "resource-chip"
        };

        private string GetStatusChipClass(string? status) => status switch
        {
            "Active" => "resource-status-chip resource-status-active",
            "Inactive" => "resource-status-chip resource-status-inactive",
            "Offboarded" => "resource-status-chip resource-status-offboarded",
            _ => "resource-status-chip"
        };
        private void OnSearchInput(InputEventArgs args)
        {
            SearchText = args.Value?.ToString() ?? string.Empty;
        }
        private string GetResourceInitials(string? resourceName)
        {
            if (string.IsNullOrWhiteSpace(resourceName))
                return "NA";

            var parts = resourceName
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (parts.Length == 1)
            {
                var single = parts[0].Trim().ToUpperInvariant();
                return single.Length >= 2 ? single[..2] : single;
            }

            return string.Concat(parts.Take(2).Select(x => char.ToUpperInvariant(x[0])));
        }

        private string DisplayText(object? value)
        {
            var text = value?.ToString();
            return string.IsNullOrWhiteSpace(text) ? "Not set" : text;
        }

        private string FormatMoney(decimal value)
        {
            return $"Ksh{value:N2}";
        }

        private string FormatNumber(decimal value)
        {
            return value.ToString("N2");
        }

        private int GetResourceProfileScore(ResourceModel? resource)
        {
            if (resource is null)
                return 0;

            var score = 0;

            if (!string.IsNullOrWhiteSpace(resource.ResourceName)) score += 15;
            if (!string.IsNullOrWhiteSpace(resource.ResourceType)) score += 15;
            if (!string.IsNullOrWhiteSpace(resource.ResourceStatus)) score += 15;
            if (!string.IsNullOrWhiteSpace(resource.ResourceAvailability)) score += 15;
            if (!string.IsNullOrWhiteSpace(resource.ResourceLocation)) score += 15;
            if (resource.ResourceCost > 0) score += 15;
            if (resource.MaxUnits > 0) score += 10;

            return Math.Min(score, 100);
        }

        private int GetResourceHealthScore(ResourceModel? resource)
        {
            if (resource is null)
                return 0;

            var score = GetResourceProfileScore(resource);

            if (string.Equals(resource.ResourceStatus, "Active", StringComparison.OrdinalIgnoreCase))
                score += 5;

            if (string.Equals(resource.ResourceAvailability, "Available", StringComparison.OrdinalIgnoreCase))
                score += 5;

            return Math.Min(score, 100);
        }

        private decimal GetResourceUtilizationPercent(ResourceModel? resource)
        {
            if (resource is null || resource.MaxUnits <= 0)
                return 0;

            // Current page does not yet expose allocation usage here, so this shows a safe low utilization indicator.
            return Math.Min(8, resource.MaxUnits);
        }

        private string GetResourceUtilizationText(ResourceModel? resource)
        {
            return $"{GetResourceUtilizationPercent(resource):N0}%";
        }

        private string GetRemainingCapacityText(ResourceModel? resource)
        {
            if (resource is null)
                return "0.00";

            return $"{resource.MaxUnits:N2}";
        }

        private async Task OpenOffboardingInsteadOfDeleteAsync()
        {
            var resource = resourcePendingDelete;

            CloseDeleteDialog();

            if (resource is not null)
                await OpenOffboardingDialogAsync(resource);
        }
    }
}