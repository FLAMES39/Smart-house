using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Mysqlx.Crud;
using SmartHouse.Pages.Projectinitialization.Resources;
using SmartHouse.Pages.PublicClass;

public class ResourceRepository
{
    private readonly string _connectionString;
	private readonly string SelectedProjectcode;
	private readonly PublicClass publicClassInstance = new();

	public ResourceRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
		SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
	}

    public async Task<IEnumerable<ResourceModel>> GetResourcesAsync(string status = null)
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            string sqlQuery = "SELECT * FROM Resources";
            // Apply status filter if status is provided
            if (!string.IsNullOrEmpty(status) && status != "All")
            {
                // Check if WHERE clause already exists
                if (sqlQuery.Contains("WHERE"))
                {
                    sqlQuery += " AND resourcestatus = @Status and projectcode=@ProjectCode order by resourceid";
                }
                else
                {
                    sqlQuery += " WHERE resourcestatus = @Status and projectcode=@ProjectCode order by resourceid";
                }
            }

            return await db.QueryAsync<ResourceModel>(sqlQuery, new { Status = status, ProjectCode = SelectedProjectcode });
        }
    }
    public async Task UpdateResourceAsync(ResourceModel resource)
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            string sqlQuery = @"UPDATE Resources 
                            SET ResourceName = @ResourceName,
                                ResourceType = @ResourceType, 
                                ResourceStatus = @ResourceStatus, 
                                ResourceAvailability = @ResourceAvailability,
                                ResourceCost = @ResourceCost,
                                MaxUnits=@MaxUnits
                            WHERE ResourceId = @ResourceId and ProjectCode=@projectcode";

            int affectedRows = await db.ExecuteAsync(sqlQuery, resource);
        }
    }


    public async Task<bool> DeleteResourceAsync(string resourceId)
    {
        using (IDbConnection dbConnection = new MySqlConnection(_connectionString))
        {
            string deleteQuery = "DELETE FROM resources WHERE resourceid = @resourceid and ProjectCode=@projectcode";

            var parameters = new { resourceid = resourceId, ProjectCode = SelectedProjectcode };

            int rowsAffected = await dbConnection.ExecuteAsync(deleteQuery, parameters);

            return rowsAffected > 0;
        }
    }
}
