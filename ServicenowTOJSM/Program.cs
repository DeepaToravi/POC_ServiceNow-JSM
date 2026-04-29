using Microsoft.Extensions.Configuration;
using ServiceNowConsoleFetch;

namespace ServiceNowDynamicFetch
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            IConfiguration config = new ConfigurationBuilder()
                .AddJsonFile("appsettings.json")
                .Build();

         
            string sourceUrl = config["ServiceNow:SourceUrl"];
            string sourceUser = config["ServiceNow:Username"];
            string sourcePass = config["ServiceNow:Password"];
            string sourceOrganization= config["ServiceNow:source_organization"];

            // Destination
            string jiraUrl = config["Jira:BaseUrl"];
            string jiraUser = config["Jira:Email"];
            string jiraToken = config["Jira:ApiToken"];

            HttpClient httpClient = new HttpClient();
            var serviceNow = new ServiceNowFetcher(
                sourceUrl,
                sourceUser,
                sourcePass,
                sourceOrganization,
                httpClient
            );
            //var jira = new JiraFetcher(jiraUrl, jiraUser, jiraToken);

            //Fetch Source Projects ---------------
            Console.WriteLine("Fetching ServiceNow Tables...");
            var sourceProjects = await serviceNow.GetServiceNowTables(
                sourceUser,
                sourcePass,
                sourceUrl,
                sourceOrganization
            );

            //Fetch Destination Projects ---------------
            Console.WriteLine("Fetching Destination Projects...");

            var destProjects = await serviceNow.GetJiraProjects(
                jiraUrl, jiraUser, jiraToken);


            //Display Source Projects
            Console.WriteLine("\n===== SOURCE PROJECTS =====");
            for (int i = 0; i < sourceProjects.Count; i++)
            {
                Console.WriteLine($"{i + 1}. {sourceProjects[i]}");
            }

            //Select an Source Project
            Console.Write("Select Source Project: ");
            int sourceIndex = Convert.ToInt32(Console.ReadLine()) - 1;
            string selectedSourceProject = sourceProjects[sourceIndex];

            Console.WriteLine("\n===== DESTINATION PROJECTS =====");

            for (int i = 0; i < destProjects.Count; i++)
            {
                Console.WriteLine($"{i + 1}. {destProjects[i]}");
            }


            await serviceNow.Run();
        }
    }
}