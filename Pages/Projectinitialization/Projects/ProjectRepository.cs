using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using SmartHouse.Pages.Projectinitialization.Projects;

public class ProjectRepository
{
    private readonly string _connectionString;

    public ProjectRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
    }

    public async Task<IEnumerable<ProjectModel>> GetProjectsAsync(string status = null)
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            string sqlQuery = "SELECT ProjectId, ProjectName, StartDate, EndDate, Location, Status, Progress FROM Projects";

            // Apply status filter if status is provided
            if (!string.IsNullOrEmpty(status) && status != "All")
            {
                // Check if WHERE clause already exists
                if (sqlQuery.Contains("WHERE"))
                {
                    sqlQuery += " AND Status = @Status order by ProjectId";
                }
                else
                {
                    sqlQuery += " WHERE Status = @Status order by ProjectId";
                }
            }

            return await db.QueryAsync<ProjectModel>(sqlQuery, new { Status = status });
        }
    }
    public async Task UpdateProjectAsync(ProjectModel project)
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            string sqlQuery = @"UPDATE Projects 
                                SET ProjectName = @ProjectName, 
                                    StartDate = @StartDate, 
                                    EndDate = @EndDate, 
                                    Location = @Location, 
                                    Status = @Status 
                                WHERE ProjectId = @ProjectId";
            await db.ExecuteAsync(sqlQuery, project);
        }
    }
    public async Task<IEnumerable<ProjectModel>> FetchProjectsAsync(string startDate, string endDate, string status)
    {
        // Base query with date filtering
        var query = @"SELECT * FROM Projects 
                  WHERE StartDate <= @EndDate 
                  AND EndDate >= @StartDate";

        // Add status filter only if needed
        if (!string.IsNullOrEmpty(status) && status != "All Projects")
        {
            query += " AND Status = @Status";
        }

        // Always apply ORDER BY
        query += " ORDER BY ProjectId";

        using (var connection = new MySqlConnection(_connectionString))
        {
            return await connection.QueryAsync<ProjectModel>(query, new
            {
                StartDate = startDate,
                EndDate = endDate,
                Status = status != "All Projects" ? status : null
            });
        }
    }

    public async Task<bool> DeleteProjectAsync(string projectId)
    {
        using (IDbConnection dbConnection = new MySqlConnection(_connectionString))
        {
            string deleteQuery = "DELETE FROM Projects WHERE ProjectId = @ProjectId";

            var parameters = new { ProjectId = projectId };

            int rowsAffected = await dbConnection.ExecuteAsync(deleteQuery, parameters);

            return rowsAffected > 0;
        }
    }
}
