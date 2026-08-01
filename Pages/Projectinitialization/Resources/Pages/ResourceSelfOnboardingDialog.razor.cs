using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;
using SmartHouse.Pages.Projectinitialization.Resources.State;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.ImageEditor;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Navigations;
using Syncfusion.Blazor.Notifications;
using System.Text.Json;

namespace SmartHouse.Pages.Projectinitialization.Resources.Components;

public partial class ResourceSelfOnboardingDialog
{
    private const int MaxOpenSections = 2;
    private const long MaxUploadSize = 10 * 1024 * 1024;
    private bool _hasLoaded;
    [Inject] private IResourceOnboardingService ResourceOnboardingService { get; set; } = default!;
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;
    private readonly LinkedList<string> _expandedReviewSections = new();
    [Parameter] public EventCallback OnCompleted { get; set; }
    [Parameter] public EventCallback OnCloseRequested { get; set; }
    private SfStepper? _stepper;
    private SfToast? _toast;

    private SfGrid<ResourceEducationRequest>? _educationGrid;
    private SfGrid<ResourceBenevolenceRequest>? _benevolenceGrid;
    private SfGrid<ResourceStatutoryRequest>? _statutoryGrid;

    private SfUploader? _educationUploader;
    private SfUploader? _benevolenceUploader;
    private SfUploader? _statutoryUploader;

    private SfImageEditor? _imageEditor;

    private ResourceOnboardingProfile? _profile;
    private string? _profileImagePreview;

    private readonly List<ResourceEducationRequest> _educationRecords = new();
    private readonly List<ResourceBenevolenceRequest> _benevolenceRecords = new();
    private readonly List<ResourceStatutoryRequest> _statutoryRecords = new();

    private ResourceEducationRequest _educationEditor = new();
    private ResourceBenevolenceRequest _benevolenceEditor = new();
    private ResourceStatutoryRequest _statutoryEditor = new();

    private int? _editingEducationIndex;
    private int? _editingBenevolenceIndex;
    private int? _editingStatutoryIndex;

    private bool _showEducationDialog;
    private bool _showBenevolenceDialog;
    private bool _showStatutoryDialog;

    private bool _showImageEditorDialog;
    private bool _showDocumentViewerDialog;

    private string? _documentViewerSource;
    private string _documentViewerTitle = "Document Preview";

    private bool _isLoading = true;
    private bool _isBusy;
    private int _activeStep;

    private readonly List<OnboardingStepItem> _stepItems =
    [
        new("Personal", "fa fa-user"),
        new("Education", "fa fa-graduation-cap"),
        new("Benevolence", "fa fa-users"),
        new("Statutory", "fa fa-file-alt"),
        new("Review", "fa fa-check")
    ];

    private readonly List<string> _benevolenceTypes =
    [
        "Beneficiary",
        "Child",
        "Contact",
        "Emergency Contact",
        "Next of Kin"
    ];

    private readonly List<string> _genders =
    [
        "Male",
        "Female",
        "Other"
    ];

    private readonly List<string> _beneficiaryStatuses =
    [
        "Active",
        "Inactive",
        "Deceased",
        "None"
    ];

    private readonly LinkedList<string> _expandedSections = new();

    protected override Task OnInitializedAsync()
    {
        OpenDefaultSectionsForStep(0);
        return Task.CompletedTask;
    }

    private async Task LoadAsync()
    {
        try
        {
            _isLoading = true;
            await InvokeAsync(StateHasChanged);

            _profile = await ResourceOnboardingService.GetCurrentUserProfileAsync();

            if (_profile is null)
                return;

            BuildProfilePreview();

            if (_profile.ResourceId is not null and > 0)
            {
                var pending = await ResourceOnboardingService.GetPendingOnboardingAsync(_profile.ResourceId.Value);

                if (pending is not null)
                {
                    _profile = pending.Profile;
                    BuildProfilePreview();

                    _educationRecords.Clear();
                    _educationRecords.AddRange(pending.EducationRecords.Select(ToEducationRequest));

                    _benevolenceRecords.Clear();
                    _benevolenceRecords.AddRange(pending.BenevolenceRecords.Select(ToBenevolenceRequest));

                    _statutoryRecords.Clear();
                    _statutoryRecords.AddRange(pending.StatutoryRecords.Select(ToStatutoryRequest));
                }

                await RestoreLocalDraftAsync();
            }
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OnStepperChangedAsync(StepperChangedEventArgs args)
    {
        if (_isBusy)
            return;

        _activeStep = args.ActiveStep;
        OpenDefaultSectionsForStep(_activeStep);
        await SaveLocalDraftAsync();
        await InvokeAsync(StateHasChanged);
    }

    private async Task NavigateToStepAsync(int step)
    {
        if (_isBusy)
            return;

        if (step < 0 || step >= _stepItems.Count)
            return;

        _activeStep = step;
        OpenDefaultSectionsForStep(_activeStep);

        if (_stepper is not null)
            _stepper.ActiveStep = _activeStep;

        await SaveLocalDraftAsync();
        await InvokeAsync(StateHasChanged);
    }

    private async Task PreviousStepAsync()
    {
        if (_isBusy || _activeStep <= 0)
            return;

        _activeStep--;
        OpenDefaultSectionsForStep(_activeStep);

        await SaveLocalDraftAsync();
    }

    private async Task NextStepAsync()
    {
        if (_isBusy)
            return;

        if (!ValidateCurrentStep(out var message))
        {
            await ShowToastAsync("Validation", message, "e-toast-warning");
            return;
        }

        if (_activeStep < _stepItems.Count - 1)
            _activeStep++;

        OpenDefaultSectionsForStep(_activeStep);

        await SaveLocalDraftAsync();
    }

    private async Task SaveDraftAsync()
    {
        if (_profile is null || _isBusy)
            return;

        try
        {
            _isBusy = true;

            var request = BuildRequest();

            await ResourceOnboardingService.SaveDraftAsync(request);
            await SaveLocalDraftAsync();

            await ShowToastAsync(
                "Draft Saved",
                "Your onboarding draft has been saved successfully.",
                "e-toast-success");
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Draft Failed", ex.Message, "e-toast-danger");
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task SubmitAsync()
    {
        if (_profile is null || _isBusy)
            return;

        if (!ValidateAll(out var message))
        {
            await ShowToastAsync("Validation", message, "e-toast-warning");
            return;
        }

        try
        {
            _isBusy = true;

            var request = BuildRequest();
            var result = await ResourceOnboardingService.SubmitOnboardingAsync(request);

            if (!result.Succeeded)
            {
                await ShowToastAsync("Submission Failed", result.Message, "e-toast-danger");
                return;
            }

            await ClearLocalDraftAsync();

            await ShowToastAsync("Submitted", result.Message, "e-toast-success");

            await OnCompleted.InvokeAsync();
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Submission Failed", ex.Message, "e-toast-danger");
        }
        finally
        {
            _isBusy = false;
        }
    }
    private async Task CloseRequestedAsync()
    {
        await OnCloseRequested.InvokeAsync();
    }
    //private async Task CloseRequestedAsync()
    //{
    //    await SaveLocalDraftAsync();

    //    await ShowToastAsync(
    //        "Draft Preserved",
    //        "Your onboarding progress has been preserved.",
    //        "e-toast-info");
    //    //_showOnboarding = false; // or whatever variable controls the dialog visibility
    //    //return Task.CompletedTask;
    //}
    private void ToggleSection(string key)
    {
        if (_expandedSections.Contains(key))
        {
            _expandedSections.Remove(key);
            return;
        }

        if (key == "ReviewPersonal")
        {
            _expandedSections.Clear();
            _expandedSections.AddLast(key);
            return;
        }

        if (_activeStep == 4 && _expandedSections.Contains("ReviewPersonal"))
        {
            _expandedSections.Remove("ReviewPersonal");
        }

        _expandedSections.AddLast(key);

        while (_expandedSections.Count > MaxOpenSections)
        {
            _expandedSections.RemoveFirst();
        }
    }

    private bool IsSectionOpen(string key)
    {
        return _expandedSections.Contains(key);
    }

    private void OpenDefaultSectionsForStep(int step)
    {
        _expandedSections.Clear();

        switch (step)
        {
            case 0:
                _expandedSections.AddLast("BasicInfo");
                _expandedSections.AddLast("Emergency");
                break;

            case 1:
                _expandedSections.AddLast("Education");
                break;

            case 2:
                _expandedSections.AddLast("Benevolence");
                break;

            case 3:
                _expandedSections.AddLast("Statutory");
                break;

            case 4:
                _expandedSections.Clear();
                _expandedSections.AddLast("ReviewPersonal");

                _expandedReviewSections.Clear();
                _expandedReviewSections.AddLast("ReviewBasic");
                _expandedReviewSections.AddLast("ReviewEmergency");
                break;
        }
    }

    private ResourceOnboardingRequest BuildRequest()
    {
        if (_profile is null)
            throw new InvalidOperationException("Resource profile has not been loaded.");

        NormalizeProfile();

        return new ResourceOnboardingRequest
        {
            Profile = _profile,
            EducationRecords = _educationRecords.Select(Clone).ToList(),
            BenevolenceRecords = _benevolenceRecords.Select(Clone).ToList(),
            StatutoryRecords = _statutoryRecords.Select(Clone).ToList(),
            Remarks = "Self onboarding submitted."
        };
    }

    private void NormalizeProfile()
    {
        if (_profile is null)
            return;

        _profile.ContactEmail = Normalize(_profile.ContactEmail);
        _profile.PhoneNo = Normalize(_profile.PhoneNo);
        _profile.Address = Normalize(_profile.Address);
        _profile.Nationality = Normalize(_profile.Nationality);

        _profile.EmergencyFullName = Normalize(_profile.EmergencyFullName);
        _profile.EmergencyEmail = Normalize(_profile.EmergencyEmail);
        _profile.EmergencyTel = Normalize(_profile.EmergencyTel);
        _profile.EmergencyRelationship = Normalize(_profile.EmergencyRelationship);
        _profile.EmergencyAddress = Normalize(_profile.EmergencyAddress);
        _profile.EmergencyCountry = Normalize(_profile.EmergencyCountry);
        _profile.EmergencyCity = Normalize(_profile.EmergencyCity);

        _profile.KinFullName = Normalize(_profile.KinFullName);
        _profile.KinEmail = Normalize(_profile.KinEmail);
        _profile.KinTel = Normalize(_profile.KinTel);
        _profile.KinRelationship = Normalize(_profile.KinRelationship);
        _profile.KinAddress = Normalize(_profile.KinAddress);
        _profile.KinStreet = Normalize(_profile.KinStreet);
        _profile.KinCountry = Normalize(_profile.KinCountry);
        _profile.KinCity = Normalize(_profile.KinCity);
    }

    private bool ValidateCurrentStep(out string message)
    {
        message = string.Empty;

        return _activeStep switch
        {
            0 => ValidatePersonal(out message),
            1 => ValidateEducation(out message),
            2 => ValidateBenevolence(out message),
            3 => ValidateStatutory(out message),
            _ => true
        };
    }

    private bool ValidateAll(out string message)
    {
        if (!ValidatePersonal(out message))
            return false;

        if (!ValidateEducation(out message))
            return false;

        if (!ValidateBenevolence(out message))
            return false;

        if (!ValidateStatutory(out message))
            return false;

        message = string.Empty;
        return true;
    }
    private void ToggleReviewSection(string key)
    {
        if (_expandedReviewSections.Contains(key))
        {
            _expandedReviewSections.Remove(key);
            return;
        }

        _expandedReviewSections.AddLast(key);

        while (_expandedReviewSections.Count > MaxOpenSections)
            _expandedReviewSections.RemoveFirst();
    }

    private Task ToggleReviewSectionAsync(string key)
    {
        ToggleReviewSection(key);
        return Task.CompletedTask;
    }

    private bool IsReviewSectionOpen(string key)
    {
        return _expandedReviewSections.Contains(key);
    }
    private bool ValidatePersonal(out string message)
    {
        message = string.Empty;

        if (_profile is null)
        {
            message = "Resource profile is not loaded.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.ContactEmail))
        {
            message = "Email address is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.PhoneNo))
        {
            message = "Phone number is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.Address))
        {
            message = "Address is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.Nationality))
        {
            message = "Nationality is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.EmergencyFullName))
        {
            message = "Emergency contact full name is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.EmergencyTel))
        {
            message = "Emergency contact telephone is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.KinFullName))
        {
            message = "Next of kin full name is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_profile.KinTel))
        {
            message = "Next of kin telephone is required.";
            return false;
        }

        return true;
    }

    private bool ValidateEducation(out string message)
    {
        message = string.Empty;

        if (_educationRecords.Count == 0)
        {
            message = "At least one education record is required.";
            return false;
        }

        var invalid = _educationRecords.Any(x =>
            string.IsNullOrWhiteSpace(x.EducationLevelName) ||
            string.IsNullOrWhiteSpace(x.Major) ||
            string.IsNullOrWhiteSpace(x.Institution));

        if (invalid)
        {
            message = "Education level, major, and institution are required for every education record.";
            return false;
        }

        return true;
    }

    private bool ValidateBenevolence(out string message)
    {
        message = string.Empty;

        if (_benevolenceRecords.Count == 0)
        {
            message = "At least one benevolence record is required.";
            return false;
        }

        var invalid = _benevolenceRecords.Any(x =>
            string.IsNullOrWhiteSpace(x.Type) ||
            string.IsNullOrWhiteSpace(x.FullName) ||
            string.IsNullOrWhiteSpace(x.Relationship));

        if (invalid)
        {
            message = "Type, full name, and relationship are required for every benevolence record.";
            return false;
        }

        return true;
    }

    private bool ValidateStatutory(out string message)
    {
        message = string.Empty;

        if (_statutoryRecords.Count == 0)
        {
            message = "At least one statutory record is required.";
            return false;
        }

        var invalid = _statutoryRecords.Any(x =>
            string.IsNullOrWhiteSpace(x.StatutoryCode) ||
            string.IsNullOrWhiteSpace(x.StatutoryName) ||
            string.IsNullOrWhiteSpace(x.ReferenceNumber));

        if (invalid)
        {
            message = "Statutory code, statutory name, and reference number are required for every statutory record.";
            return false;
        }

        return true;
    }

    private void OpenEducationDialog()
    {
        _editingEducationIndex = null;
        _educationEditor = new ResourceEducationRequest();
        _showEducationDialog = true;
    }

    private void EditEducation(ResourceEducationRequest row)
    {
        _editingEducationIndex = _educationRecords.IndexOf(row);
        _educationEditor = Clone(row);
        _showEducationDialog = true;
    }

    private async Task SaveEducationEditorAsync()
    {
        if (string.IsNullOrWhiteSpace(_educationEditor.EducationLevelName) ||
            string.IsNullOrWhiteSpace(_educationEditor.Major) ||
            string.IsNullOrWhiteSpace(_educationEditor.Institution))
        {
            await ShowToastAsync(
                "Validation",
                "Education level, major, and institution are required.",
                "e-toast-warning");

            return;
        }

        _educationEditor.EducationLevelName = ToProperCase(_educationEditor.EducationLevelName);
        _educationEditor.Major = ToProperCase(_educationEditor.Major);
        _educationEditor.Institution = ToProperCase(_educationEditor.Institution);

        _educationEditor.EducationLevelCode = string.IsNullOrWhiteSpace(_educationEditor.EducationLevelCode)
            ? BuildCode(_educationEditor.EducationLevelName)
            : Normalize(_educationEditor.EducationLevelCode);

        if (_editingEducationIndex is >= 0)
            _educationRecords[_editingEducationIndex.Value] = Clone(_educationEditor);
        else
            _educationRecords.Add(Clone(_educationEditor));

        CloseEducationDialog();

        await RefreshEducationGridAsync();
        await SaveLocalDraftAsync();

        await ShowToastAsync("Saved", "Education record saved successfully.", "e-toast-success");
    }

    private async Task RemoveEducationAsync(ResourceEducationRequest row)
    {
        _educationRecords.Remove(row);
        await RefreshEducationGridAsync();
        await SaveLocalDraftAsync();
    }

    private void CloseEducationDialog()
    {
        _showEducationDialog = false;
        _editingEducationIndex = null;
        _educationEditor = new ResourceEducationRequest();
    }

    private void OpenBenevolenceDialog()
    {
        _editingBenevolenceIndex = null;
        _benevolenceEditor = new ResourceBenevolenceRequest();
        _showBenevolenceDialog = true;
    }

    private void EditBenevolence(ResourceBenevolenceRequest row)
    {
        _editingBenevolenceIndex = _benevolenceRecords.IndexOf(row);
        _benevolenceEditor = Clone(row);
        _showBenevolenceDialog = true;
    }

    private async Task SaveBenevolenceEditorAsync()
    {
        if (string.IsNullOrWhiteSpace(_benevolenceEditor.Type) ||
            string.IsNullOrWhiteSpace(_benevolenceEditor.FullName) ||
            string.IsNullOrWhiteSpace(_benevolenceEditor.Relationship))
        {
            await ShowToastAsync(
                "Validation",
                "Type, full name, and relationship are required.",
                "e-toast-warning");

            return;
        }

        _benevolenceEditor.FullName = ToProperCase(_benevolenceEditor.FullName);
        _benevolenceEditor.Relationship = ToProperCase(_benevolenceEditor.Relationship);
        _benevolenceEditor.Nationality = ToProperCase(_benevolenceEditor.Nationality);
        _benevolenceEditor.PhysicalAddress = Normalize(_benevolenceEditor.PhysicalAddress);

        if (_editingBenevolenceIndex is >= 0)
            _benevolenceRecords[_editingBenevolenceIndex.Value] = Clone(_benevolenceEditor);
        else
            _benevolenceRecords.Add(Clone(_benevolenceEditor));

        CloseBenevolenceDialog();

        await RefreshBenevolenceGridAsync();
        await SaveLocalDraftAsync();

        await ShowToastAsync("Saved", "Benevolence record saved successfully.", "e-toast-success");
    }

    private async Task RemoveBenevolenceAsync(ResourceBenevolenceRequest row)
    {
        _benevolenceRecords.Remove(row);
        await RefreshBenevolenceGridAsync();
        await SaveLocalDraftAsync();
    }

    private void CloseBenevolenceDialog()
    {
        _showBenevolenceDialog = false;
        _editingBenevolenceIndex = null;
        _benevolenceEditor = new ResourceBenevolenceRequest();
    }

    private void OpenStatutoryDialog()
    {
        _editingStatutoryIndex = null;
        _statutoryEditor = new ResourceStatutoryRequest();
        _showStatutoryDialog = true;
    }

    private void EditStatutory(ResourceStatutoryRequest row)
    {
        _editingStatutoryIndex = _statutoryRecords.IndexOf(row);
        _statutoryEditor = Clone(row);
        _showStatutoryDialog = true;
    }

    private async Task SaveStatutoryEditorAsync()
    {
        if (string.IsNullOrWhiteSpace(_statutoryEditor.StatutoryCode) ||
            string.IsNullOrWhiteSpace(_statutoryEditor.StatutoryName) ||
            string.IsNullOrWhiteSpace(_statutoryEditor.ReferenceNumber))
        {
            await ShowToastAsync(
                "Validation",
                "Statutory code, statutory name, and reference number are required.",
                "e-toast-warning");

            return;
        }

        _statutoryEditor.StatutoryCode = Normalize(_statutoryEditor.StatutoryCode).ToUpperInvariant();
        _statutoryEditor.StatutoryName = ToProperCase(_statutoryEditor.StatutoryName);
        _statutoryEditor.ReferenceNumber = Normalize(_statutoryEditor.ReferenceNumber).ToUpperInvariant();

        if (_editingStatutoryIndex is >= 0)
            _statutoryRecords[_editingStatutoryIndex.Value] = Clone(_statutoryEditor);
        else
            _statutoryRecords.Add(Clone(_statutoryEditor));

        CloseStatutoryDialog();

        await RefreshStatutoryGridAsync();
        await SaveLocalDraftAsync();

        await ShowToastAsync("Saved", "Statutory record saved successfully.", "e-toast-success");
    }

    private async Task RemoveStatutoryAsync(ResourceStatutoryRequest row)
    {
        _statutoryRecords.Remove(row);
        await RefreshStatutoryGridAsync();
        await SaveLocalDraftAsync();
    }

    private void CloseStatutoryDialog()
    {
        _showStatutoryDialog = false;
        _editingStatutoryIndex = null;
        _statutoryEditor = new ResourceStatutoryRequest();
    }

    private async Task RefreshEducationGridAsync()
    {
        if (_educationGrid is not null)
            await _educationGrid.Refresh();

        await InvokeAsync(StateHasChanged);
    }

    private async Task RefreshBenevolenceGridAsync()
    {
        if (_benevolenceGrid is not null)
            await _benevolenceGrid.Refresh();

        await InvokeAsync(StateHasChanged);
    }

    private async Task RefreshStatutoryGridAsync()
    {
        if (_statutoryGrid is not null)
            await _statutoryGrid.Refresh();

        await InvokeAsync(StateHasChanged);
    }

    private async Task OnEducationUploadChangedAsync(UploadChangeEventArgs args)
    {
        var uploaded = await ReadUploadedFileAsync(args);
        ApplyDocument(_educationEditor, uploaded);
    }

    private async Task OnBenevolenceUploadChangedAsync(UploadChangeEventArgs args)
    {
        var uploaded = await ReadUploadedFileAsync(args);
        ApplyDocument(_benevolenceEditor, uploaded);
    }

    private async Task OnStatutoryUploadChangedAsync(UploadChangeEventArgs args)
    {
        var uploaded = await ReadUploadedFileAsync(args);
        ApplyDocument(_statutoryEditor, uploaded);
    }

    private void RemoveEducationDocument()
    {
        ClearDocument(_educationEditor);
    }

    private void RemoveBenevolenceDocument()
    {
        ClearDocument(_benevolenceEditor);
    }

    private void RemoveStatutoryDocument()
    {
        ClearDocument(_statutoryEditor);
    }

    private static void ApplyDocument(ResourceEducationRequest target, UploadedDocument document)
    {
        target.DocumentName = document.Name;
        target.DocumentContentType = document.ContentType;
        target.DocumentContent = document.Content;
    }

    private static void ApplyDocument(ResourceBenevolenceRequest target, UploadedDocument document)
    {
        target.DocumentName = document.Name;
        target.DocumentContentType = document.ContentType;
        target.DocumentContent = document.Content;
    }

    private static void ApplyDocument(ResourceStatutoryRequest target, UploadedDocument document)
    {
        target.DocumentName = document.Name;
        target.DocumentContentType = document.ContentType;
        target.DocumentContent = document.Content;
    }

    private static void ClearDocument(ResourceEducationRequest target)
    {
        target.DocumentName = null;
        target.DocumentContentType = null;
        target.DocumentContent = null;
    }

    private static void ClearDocument(ResourceBenevolenceRequest target)
    {
        target.DocumentName = null;
        target.DocumentContentType = null;
        target.DocumentContent = null;
    }

    private static void ClearDocument(ResourceStatutoryRequest target)
    {
        target.DocumentName = null;
        target.DocumentContentType = null;
        target.DocumentContent = null;
    }

    private static async Task<UploadedDocument> ReadUploadedFileAsync(UploadChangeEventArgs args)
    {
        var file = args.Files.FirstOrDefault();

        if (file is null)
            throw new InvalidOperationException("No file was selected.");

        if (file.File.Size > MaxUploadSize)
            throw new InvalidOperationException("Uploaded file exceeds the allowed 10MB limit.");

        await using var stream = file.File.OpenReadStream(MaxUploadSize);
        using var memory = new MemoryStream();

        await stream.CopyToAsync(memory);

        return new UploadedDocument(
            file.FileInfo.Name,
            file.File.ContentType,
            memory.ToArray());
    }

    private async Task ViewEducationDocument(ResourceEducationRequest row)
    {
        await OpenDocumentViewerAsync(
            row.DocumentName,
            row.DocumentContentType,
            row.DocumentContent);
    }

    private async Task ViewBenevolenceDocument(ResourceBenevolenceRequest row)
    {
        await OpenDocumentViewerAsync(
            row.DocumentName,
            row.DocumentContentType,
            row.DocumentContent);
    }

    private async Task ViewStatutoryDocument(ResourceStatutoryRequest row)
    {
        await OpenDocumentViewerAsync(
            row.DocumentName,
            row.DocumentContentType,
            row.DocumentContent);
    }

    private async Task OpenDocumentViewerAsync(
        string? documentName,
        string? contentType,
        byte[]? content)
    {
        if (content is null || content.Length == 0)
        {
            await ShowToastAsync("Document", "No document is attached.", "e-toast-warning");
            return;
        }

        var resolvedContentType = string.IsNullOrWhiteSpace(contentType)
            ? ResolveContentType(documentName)
            : contentType;

        if (!string.Equals(resolvedContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            await ShowToastAsync(
                "Preview Not Available",
                "Only PDF documents can be opened in the PDF viewer.",
                "e-toast-warning");

            return;
        }

        _documentViewerTitle = string.IsNullOrWhiteSpace(documentName)
            ? "Document Preview"
            : documentName;

        _documentViewerSource = $"data:{resolvedContentType};base64,{Convert.ToBase64String(content)}";
        _showDocumentViewerDialog = true;
    }

    //private async Task OpenImageEditorAsync()
    //{
    //    _showImageEditorDialog = true;
    //    await InvokeAsync(StateHasChanged);
    //}
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || _hasLoaded)
            return;

        _hasLoaded = true;

        await LoadAsync();
        await InvokeAsync(StateHasChanged);
    }
    private async Task OnImageEditorDialogOpenedAsync()
    {
        if (_imageEditor is null)
            return;

        try
        {
            await Task.Delay(400);

            _imageEditorReady = true;

            if (!string.IsNullOrWhiteSpace(_profileImagePreview))
            {
                await _imageEditor.OpenAsync(_profileImagePreview);
            }
            else
            {
                _imageEditorHasImage = false;
            }

            _imageEditorHasImage = true;

            await Task.Delay(300);
            await JsRuntime.InvokeVoidAsync("triggerResizeEvent");
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Image Error", ex.Message, "e-toast-danger");
        }
    }
    private async Task OnImageEditorCreatedAsync()
    {
        if (_imageEditor is null)
            return;

        _imageEditorReady = true;

        await Task.Delay(500);

        if (!string.IsNullOrWhiteSpace(_profileImagePreview))
        {
            await _imageEditor.OpenAsync(_profileImagePreview);
            _imageEditorHasImage = true;
        }
    }

    private Task OnImageEditorFileOpenedAsync(FileOpenEventArgs args)
    {
        _imageEditorHasImage = true;
        return Task.CompletedTask;
    }
    private async Task OpenImageEditorAsync()
    {
        _imageEditorReady = false;
        _imageEditorHasImage = !string.IsNullOrWhiteSpace(_profileImagePreview);

        _showImageEditorDialog = true;
        await InvokeAsync(StateHasChanged);
    }

    private async Task LoadImageEditorAsync()
    {
        if (_imageEditor is null)
            return;

        await InvokeAsync(async () =>
        {
            await Task.Delay(1000);

            if (!string.IsNullOrWhiteSpace(_profileImagePreview))
            {
                await _imageEditor.OpenAsync(_profileImagePreview);
            }
            else
            {
                await _imageEditor.OpenAsync("/images/default-profile.png");
            }

            await InvokeAsync(StateHasChanged);
        });
    }

    private async Task CloseImageEditorAsync()
    {
        _showImageEditorDialog = false;
        await InvokeAsync(StateHasChanged);
    }

    private async Task ApplyImageEditorAsync()
    {
        if (_imageEditor is null || _profile is null)
            return;

        try
        {
            var imageDataUrl = await _imageEditor.GetImageDataUrlAsync();

            if (string.IsNullOrWhiteSpace(imageDataUrl) || !imageDataUrl.Contains(','))
            {
                await ShowToastAsync("Image", "The image could not be captured.", "e-toast-warning");
                return;
            }

            var commaIndex = imageDataUrl.IndexOf(',');
            var base64 = imageDataUrl[(commaIndex + 1)..];
            var imageBytes = Convert.FromBase64String(base64);

            _profile.Picture = imageBytes;
            _profile.PictureContentType = "image/png";
            //_profileImagePreview = imageDataUrl;
            _profileImagePreview = $"{imageDataUrl}#{Guid.NewGuid()}";
            _showImageEditorDialog = false;

            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Image Error", ex.Message, "e-toast-danger");
        }
    }
    private void BuildProfilePreview()
    {
        if (_profile?.Picture is null || _profile.Picture.Length == 0)
        {
            _profileImagePreview = null;
            return;
        }

        var contentType = string.IsNullOrWhiteSpace(_profile.PictureContentType)
            ? "image/png"
            : _profile.PictureContentType;

        _profileImagePreview = $"data:{contentType};base64,{Convert.ToBase64String(_profile.Picture)}";
    }

    //private async Task SaveLocalDraftAsync()
    //{
    //    if (_profile?.ResourceId is null or <= 0)
    //        return;

    //    var draft = new ResourceOnboardingLocalDraft
    //    {
    //        ActiveStep = _activeStep,
    //        ExpandedSections = _expandedSections.ToList(),
    //        Profile = _profile,
    //        EducationRecords = _educationRecords,
    //        BenevolenceRecords = _benevolenceRecords,
    //        StatutoryRecords = _statutoryRecords
    //    };

    //    await JsRuntime.InvokeVoidAsync(
    //        "localStorage.setItem",
    //        DraftStorageKey(),
    //        JsonSerializer.Serialize(draft));
    //}
    private async Task SaveLocalDraftAsync()
    {
        if (_profile?.ResourceId is null or <= 0)
            return;

        var uiState = new ResourceOnboardingUiState
        {
            ActiveStep = _activeStep,
            ExpandedSections = _expandedSections.ToList(),
            ExpandedReviewSections = _expandedReviewSections.ToList()
        };

        var json = JsonSerializer.Serialize(uiState);

        await JsRuntime.InvokeVoidAsync(
            "localStorage.setItem",
            GetDraftStorageKey(),
            json);
    }

    private async Task RestoreLocalDraftAsync()
    {
        if (_profile?.ResourceId is null or <= 0)
            return;

        var json = await JsRuntime.InvokeAsync<string?>(
            "localStorage.getItem",
            GetDraftStorageKey());

        if (string.IsNullOrWhiteSpace(json))
            return;

        var uiState = JsonSerializer.Deserialize<ResourceOnboardingUiState>(json);

        if (uiState is null)
            return;

        _activeStep = uiState.ActiveStep;

        _expandedSections.Clear();
        foreach (var section in uiState.ExpandedSections)
            _expandedSections.AddLast(section);

        _expandedReviewSections.Clear();
        foreach (var section in uiState.ExpandedReviewSections)
            _expandedReviewSections.AddLast(section);
    }
    private sealed class ResourceOnboardingUiState
    {
        public int ActiveStep { get; set; }

        public List<string> ExpandedSections { get; set; } = new();

        public List<string> ExpandedReviewSections { get; set; } = new();
    }
    private string GetDraftStorageKey()
    {
        var resourceId = _profile?.ResourceId ?? 0;
        return $"resource-onboarding-{resourceId}";
    }
    private async Task ClearLocalDraftAsync()
    {
        if (_profile?.ResourceId is null or <= 0)
            return;

        await JsRuntime.InvokeVoidAsync(
            "localStorage.removeItem",
            GetDraftStorageKey());
    }

    private string DraftStorageKey()
    {
        return $"smarthouse-resource-self-onboarding-{_profile?.ResourceId}";
    }

    private async Task ExportReviewAsync()
    {
        await JsRuntime.InvokeVoidAsync("window.print");
    }

    private async Task ShowToastAsync(string title, string content, string cssClass)
    {
        if (_toast is null)
            return;

        await _toast.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass
        });
    }


    private static ResourceEducationRequest ToEducationRequest(ResourceEducationRecord row)
    {
        return new ResourceEducationRequest
        {
            EducationLevelCode = row.EducationLevelCode,
            EducationLevelName = row.EducationLevelName,
            Major = row.Major,
            Institution = row.Institution,
            DateFrom = row.DateFrom,
            DateTo = row.DateTo,
            DocumentName = row.DocumentName,
            DocumentContentType = row.DocumentContentType,
            DocumentContent = row.DocumentContent
        };
    }

    private static ResourceBenevolenceRequest ToBenevolenceRequest(ResourceBenevolenceRecord row)
    {
        return new ResourceBenevolenceRequest
        {
            Type = row.Type,
            FullName = row.FullName,
            Gender = row.Gender,
            Relationship = row.Relationship,
            DateOfBirth = row.DateOfBirth,
            Telephone1 = row.Telephone1,
            Telephone2 = row.Telephone2,
            Status = row.Status,
            Nationality = row.Nationality,
            PhysicalAddress = row.PhysicalAddress,
            DocumentName = row.DocumentName,
            DocumentContentType = row.DocumentContentType,
            DocumentContent = row.DocumentContent
        };
    }

    private static ResourceStatutoryRequest ToStatutoryRequest(ResourceStatutoryRecord row)
    {
        return new ResourceStatutoryRequest
        {
            StatutoryCode = row.StatutoryCode,
            StatutoryName = row.StatutoryName,
            ReferenceNumber = row.ReferenceNumber,
            DocumentName = row.DocumentName,
            DocumentContentType = row.DocumentContentType,
            DocumentContent = row.DocumentContent
        };
    }

    private static string Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim();
    }

    private static string ToProperCase(string? value)
    {
        var normalized = Normalize(value);

        if (string.IsNullOrWhiteSpace(normalized))
            return string.Empty;

        var parts = normalized
            .ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return string.Join(
            ' ',
            parts.Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static string BuildCode(string value)
    {
        var normalized = Normalize(value)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();

        return normalized.Length <= 12
            ? normalized
            : normalized[..12];
    }

    private static string ResolveContentType(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return "application/octet-stream";

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        return extension switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/octet-stream"
        };
    }

    private static T Clone<T>(T source)
    {
        return JsonSerializer.Deserialize<T>(
            JsonSerializer.Serialize(source))!;
    }

    private sealed record OnboardingStepItem(
        string Title,
        string IconCss);

    private sealed record UploadedDocument(
        string Name,
        string ContentType,
        byte[] Content);
    private Task ToggleSectionAsync(string key)
    {
        ToggleSection(key);
        return Task.CompletedTask;
    }
    private bool _imageEditorReady;
    private bool _imageEditorHasImage;
    private sealed class ResourceOnboardingLocalDraft
    {
        public int ActiveStep { get; set; }

        public List<string> ExpandedSections { get; set; } = [];

        public ResourceOnboardingProfile? Profile { get; set; }

        public List<ResourceEducationRequest>? EducationRecords { get; set; }

        public List<ResourceBenevolenceRequest>? BenevolenceRecords { get; set; }

        public List<ResourceStatutoryRequest>? StatutoryRecords { get; set; }
    }
}