using Microsoft.AspNetCore.Components;
using System.Threading.Tasks;
using SmartHouse.Pages.LoginShared;

namespace SmartHouse.Pages.Users
{
    public partial class Login
    {
        private LoginModel UserInfo = new LoginModel();
        private bool loginFailed = false;

        [Inject]
        public UserRepository? UserRepository { get; set; }

        [Inject]
        public NavigationManager? NavigationManager { get; set; }  // Marked as nullable

        private async Task HandleValidSubmit()
        {
            bool isAuthenticated = await AuthenticateUser(UserInfo.Username, UserInfo.Password);
            if (isAuthenticated)
            {

                NavigationManager?.NavigateTo("/Mainscreen");  // Use null-conditional operator
            }
            else
            {
                loginFailed = true;
            }
        }

        private async Task<bool> AuthenticateUser(string username, string password)
        {
            var user = await UserRepository.GetUserAsync(username, password);
            return user != null;
        }
    }
}
