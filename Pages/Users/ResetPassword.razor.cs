using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using SmartHouse.Modules.Security.Authentication.Dtos;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Users
{
    public partial class ResetPassword
    {
        private readonly ResetPasswordRequest _model = new();
        private SfToast? _toast;
        private bool _isBusy;

        protected override void OnInitialized()
        {
            var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
            var query = QueryHelpers.ParseQuery(uri.Query);

            if (query.TryGetValue("uid", out var uid))
                _model.UserId = uid.ToString();

            if (query.TryGetValue("db", out var db))
                _model.DatabaseCode = db.ToString();
        }

        private async Task ResetPasswordAsync()
        {
            if (_isBusy)
                return;

            try
            {
                _isBusy = true;

                await PasswordResetService.ResetPasswordAsync(_model);

                await ShowToastAsync(
                    "Password Updated",
                    "Your password has been reset successfully.",
                    "e-toast-success");

                NavigationManager.NavigateTo("/login", forceLoad: false);
            }
            catch
            {
                await ShowToastAsync(
                    "Reset Failed",
                    "Invalid OTP or password reset request.",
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