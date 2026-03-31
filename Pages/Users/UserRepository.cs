using MySqlConnector;
using Dapper;
using System.Text.RegularExpressions;


namespace SmartHouse.Pages.Users
{
    public class UserRepository
    {
        private readonly IConfiguration _configuration;

        public UserRepository(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task<LoginModel> GetUserAsync(string username, string password)
        {
            using (var connection = new MySqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                try
                {
                    var user = await connection.QuerySingleOrDefaultAsync<LoginModel>(
                        "SELECT * FROM Users WHERE Username = @Username",
                        new { Username = username });

                    if (user != null && BCrypt.Net.BCrypt.Verify(password, user.Password))
                    {
                        return user;
                    }

                    return null;
                }
                catch (MySqlException ex)
                {
                    throw new Exception("An error occurred while retrieving the user", ex);
                }
            }
        }

        public async Task<bool> CreateUserAsync(string username, string password)
        {
            using (var connection = new MySqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                try
                {
                    string passwordHash = BCrypt.Net.BCrypt.HashPassword(password);

                    var result = await connection.ExecuteAsync(
                        "INSERT INTO Users (Username, Password) VALUES (@Username, @PasswordHash)",
                        new { Username = username, PasswordHash = passwordHash });

                    return result > 0;
                }
                catch (MySqlException ex)
                {
                    throw new Exception("An error occurred while creating the user", ex);
                }
            }
        }

        public async Task<bool> TestDatabaseConnectionAsync()
        {
            using (var connection = new MySqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                try
                {
                    await connection.OpenAsync();
                    return true;
                }
                catch (Exception ex)
                {
                    // Log the exception (logging mechanism not shown here)
                    Console.WriteLine(ex.Message);
                    return false;
                }
            }
        }

        public async Task EnsureUsersTableExistsAsync()
        {
            using (var connection = new MySqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                var query = @"
                CREATE TABLE IF NOT EXISTS Users (
                    Id INT PRIMARY KEY AUTO_INCREMENT,
                    Username VARCHAR(255) NOT NULL UNIQUE,
                    Password VARCHAR(255) NOT NULL
                );";

                await connection.ExecuteAsync(query);
            }
        }
        public IEnumerable<string> PasswordStrength(string password)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                yield return "Password is required!";
                yield break;
            }
            if (password.Length < 8)
                yield return "Password must be at least of length 8";
            if (!Regex.IsMatch(password, @"[A-Z]"))
                yield return "Password must contain at least one capital letter";
            if (!Regex.IsMatch(password, @"[a-z]"))
                yield return "Password must contain at least one lowercase letter";
            if (!Regex.IsMatch(password, @"[0-9]"))
                yield return "Password must contain at least one digit";
        }
    }
}
