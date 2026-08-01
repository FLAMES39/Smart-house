using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Security.Authentication.Dtos;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Users
{
    public partial class ForgotPassword
    {
        private readonly ForgotPasswordRequest _model = new();
        private SfToast? _toast;
        private bool _isBusy;

        protected override void OnInitialized()
        {
            _model.AppCode = "PM";
        }

        private async Task SendOtpAsync()
        {
            if (_isBusy)
                return;

            try
            {
                _isBusy = true;

                await PasswordResetService.RequestPasswordResetAsync(_model);

                await ShowToastAsync(
                    "OTP Sent",
                    "If the account exists, an OTP has been sent to the registered email and phone number.",
                    "e-toast-success");

                NavigationManager.NavigateTo(
                    $"/reset-password?email={Uri.EscapeDataString(_model.Email)}",
                    forceLoad: false);
            }
            catch
            {
                await ShowToastAsync(
                    "Request Failed",
                    "Unable to process password reset request.",
                    "e-toast-danger");
            }
            finally
            {
                _isBusy = false;
            }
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