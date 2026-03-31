using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using Dapper;
using MySql.Data.MySqlClient;
using SmartHouse.Pages.Projectcreation.Projects;

public class ProjectService
{
    private readonly string _connectionString;

    public ProjectService(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
    }

    public async Task<IEnumerable<ProjectModel>> GetProjectsAsync()
    {
        using (var connection = new MySqlConnection(_connectionString))
        {
            string query = "SELECT projectname, projectdescription, projectid, startdate, enddate, location, status, progress FROM projectcreation";
            return await connection.QueryAsync<ProjectModel>(query);
        }
    }

    // Implement other CRUD methods as needed
}
