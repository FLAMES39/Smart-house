using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Security.Authentication.Dtos;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Users
{
    public partial class Login
    {
        private readonly LoginRequest _model = new();
        private SfToast? _toast;
        private bool _isBusy;

        protected override void OnInitialized()
        {
            _model.AppCode = "PM";
        }
        private async Task LoginAsync()
        {
            if (_isBusy)
                return;

            try
            {
                _isBusy = true;

                var result = await AuthSessionService.LoginAsync(_model);

                if (!result.Succeeded)
                {
                    await ShowToastAsync("Login Failed", result.Message, "e-toast-danger");
                    return;
                }

                await ShowToastAsync("Success", "Login successful.", "e-toast-success");

                NavigationManager.NavigateTo("/mainscreen", forceLoad: true);
            }
            catch
            {
                await ShowToastAsync("Error", "Login failed. Please try again.", "e-toast-danger");
            }
            finally
            {
                _isBusy = false;
            }
        }
        private bool _showPassword;

        private void TogglePasswordVisibility()
        {
            _showPassword = !_showPassword;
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