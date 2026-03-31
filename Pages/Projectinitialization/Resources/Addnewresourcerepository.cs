using Dapper;
using MySqlConnector;
using SmartHouse.Pages.Projectinitialization.Resources;
using System.Data;
using System.Reflection;
using System.Threading.Tasks;
using static SmartHouse.Pages.Projectinitialization.Resources.Newresource;
using static SmartHouse.Pages.Projectinitialization.Tasks.Newtask;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.PublicClass;

public class Addnewresourcerepository
{
    private readonly string _connectionString;
	private readonly string SelectedProjectcode;
	private readonly PublicClass publicClassInstance = new();

	public Addnewresourcerepository(string connectionString)
    {
        _connectionString = connectionString;
		SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
	}

    private IDbConnection Connection => new MySqlConnection(_connectionString);

    public async Task SaveResourceAsync(ResourceDetails addresource)
    {
        using (var dbConnection = Connection)
        {
            string query = @"INSERT INTO Resources
                             (resourceid, resourcename, resourcedescription, resourcecost, resourcelocation,resourcetype,resourceavailability,resourcestatus, contactname, contactemail, phoneno,contactid,role,company,notes,maxunits,projectcode)
                             VALUES (@ResourceID, @ResourceName, @ResourceDescription, @ResourceCost, @ResourceLocation,@ResourceType,@ResourceAvailability,@ResourceStatus, @ContactName, @EmailID, @PhoneNumber,@ContactId,@Role,@Company,@Notes,@MaxUnits,@ProjectCode)";

            var parameters = new
            {
                ResourceID = addresource.ResourceID,
                ResourceName = addresource.ResourceName,
                ResourceDescription = addresource.ResourceDescription,
                ResourceCost = addresource.ResourceCost,
                ResourceLocation = addresource.ResourceLocation,
                ResourceType= addresource.ResourceType,
                ResourceAvailability= addresource.ResourceAvailability,
                ResourceStatus= addresource.ResourceStatus,
                ContactName= addresource.ContactName,
                ContactId = addresource.ContactId,
                EmailID= addresource.EmailID,
                PhoneNumber= addresource.PhoneNumber,
                Role= addresource.Role,
                Company= addresource.Company,
                Notes= addresource.Notes,
                //ResourceMaxUnits = addresource.MaxUnits,
                ProjectCode = SelectedProjectcode,
                MaxUnits = addresource.MaxUnits
            };

            await dbConnection.ExecuteAsync(query, parameters);
        }
    }
    public async Task<IEnumerable<ResourceIDModel>> FetchResourceListFromDatabaseAsync()
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            string sqlQuery = "select resourceid, resourcename FROM resources where projectcode=@projectcode";
            return await db.QueryAsync<ResourceIDModel>(sqlQuery, new { ProjectCode = SelectedProjectcode });
        }
    }
}
