using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Security.Authentication.Dtos;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Users
{
    public partial class AdminCreateUser
    {
        private readonly AdminCreateUserRequest _model = new()
        {
            IsActive = true,
            RequirePasswordSetup = true
        };

        private SfToast? _toast;
        private bool _isBusy;

        private async Task CreateUserAsync()
        {
            if (_isBusy)
                return;

            try
            {
                _isBusy = true;
                if (!int.TryParse(_model.UserId, out _))
                {
                    await ShowToastAsync(
                        "Invalid Resource ID",
                        "Resource ID must be numeric because it links to resources.resourceid.",
                        "e-toast-warning");

                    return;
                }
                await AuthenticationService.CreateUserAsync(_model);

                await ShowToastAsync(
                    "User Created",
                    "The user account has been created successfully.",
                    "e-toast-success");

                _model.UserId = string.Empty;
                _model.FullName = string.Empty;
                _model.Email = string.Empty;
                _model.tel = string.Empty;
                _model.UserType = string.Empty;
                _model.IsActive = true;
                _model.RequirePasswordSetup = true;
            }
            catch (Exception ex)
            {
                await ShowToastAsync(
                    "Create Failed",
                    ex.Message,
                    "e-toast-danger");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void Cancel()
        {
            NavigationManager.NavigateTo("/");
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
    }
}