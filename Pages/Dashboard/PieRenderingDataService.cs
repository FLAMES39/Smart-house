using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using MySqlConnector;
using Dapper;

public class PieRenderingDataService
{
    public class RenderingData
    {
		public string X { get; set; }
		public int Y { get; set; }
		public string Text { get; set; }
		public string Fill { get; set; }
	}

	private readonly IConfiguration _configuration;

	public PieRenderingDataService(IConfiguration configuration)
	{
		_configuration = configuration;
	}

	private List<RenderingData> PieRenderingData { get; set; } = new List<RenderingData>();

    public async Task FetchDataAsync()
    {
        using (var connection = new MySqlConnection(_configuration.GetConnectionString("DefaultConnection")))
        {
            {
                string query = "SELECT * FROM Expenses";
                var result = await connection.QueryAsync<RenderingData>(query);
                PieRenderingData = result.AsList();
            }
        }
    }

    public List<RenderingData> GetPieRenderingData()
    {
        return PieRenderingData;
    }
}
