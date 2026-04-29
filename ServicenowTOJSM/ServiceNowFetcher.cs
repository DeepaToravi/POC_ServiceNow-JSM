using Models.Loggers;
using Models.ServiceNow;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ServiceNow.Application.Implementation;
using System;
using System.Collections.Generic;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace ServiceNowConsoleFetch
{
    public class ServiceNowFetcher
    {
        private readonly HttpClient _httpClient;
        private readonly string _url;
        private readonly string _username;
        private readonly string _password;
        private readonly string _sourceorg;

        public ServiceNowFetcher(string url, string username, string password, string sourceorg, HttpClient httpClient)
        {
            _url = url;
            _username = username;
            _password = password;
            _sourceorg = sourceorg;
            _httpClient = httpClient;
            ConfigureHttpClient();
        }

        private void ConfigureHttpClient()
        {
            var authString = Convert.ToBase64String(
                Encoding.ASCII.GetBytes($"{_username}:{_password}"));

            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Basic", authString);
        }

        public async Task Run()
        {
            var credentials = new Credentials
            {
                source_url = _url,
                source_username = _username,
                source_password = _password,
                source_organization = "ServiceNow",

            };

            ILogger logger = new ConsoleLogger();

            var sourceDestinationDetails = new SourceDestinationDetails
            {
                sourceProjectId = " ",
                sourceProjectName = "",
                destinationProjectId = "",
                destinationProjectName = " "
            };

            string hostEnvironment = AppDomain.CurrentDomain.BaseDirectory;

            var service = new ServiceNowService(credentials, hostEnvironment, logger, sourceDestinationDetails);

            string mappingDetails = BuildDefaultIncidentMapping();

            Console.WriteLine("Fetching all ServiceNow incidents...");

            Dictionary<string, object> result = await service.ReadServiceNowContents(mappingDetails);

            if (result.ContainsKey("sourceFields"))
            {
                var sourceFields = result["sourceFields"] as Dictionary<string, List<Dictionary<string, object>>>;
                Console.WriteLine($"\nTotal incidents fetched: {sourceFields?.Count ?? 0}");

                if (sourceFields != null)
                {
                    foreach (var incident in sourceFields)
                    {
                        Console.WriteLine($"\nIncident: {incident.Key}");
                        foreach (var fieldSet in incident.Value)
                        {
                            foreach (var field in fieldSet)
                            {
                                Console.WriteLine($"  {field.Key}: {field.Value}");
                            }
                        }
                    }
                }
            }
            else
            {
                Console.WriteLine("No incidents returned.");
            }
        }

        private string BuildDefaultIncidentMapping()
        {
            var mapping = new JObject
            {
                ["IssueType"] = new JArray(
                    new JObject
                    {
                        ["SourceWIType"] = "incident",
                        ["Fields"] = new JObject
                        {
                            ["number"] = "number",
                            ["short_description"] = "short_description",
                            ["description"] = "description",
                            ["state"] = "state",
                            ["priority"] = "priority",
                            ["urgency"] = "urgency",
                            ["impact"] = "impact",
                            ["category"] = "category",
                            ["subcategory"] = "subcategory",
                            ["assigned_to"] = "assigned_to",
                            ["caller_id"] = "caller_id",
                            ["opened_at"] = "opened_at",
                            ["closed_at"] = "closed_at",
                            ["resolved_at"] = "resolved_at",
                            ["sys_created_on"] = "sys_created_on",
                            ["sys_updated_on"] = "sys_updated_on"
                        },
                        ["Status"] = new JObject
                        {
                            ["1"] = "New",
                            ["2"] = "In Progress",
                            ["3"] = "On Hold",
                            ["6"] = "Resolved",
                            ["7"] = "Closed",
                            ["8"] = "Canceled"
                        },
                        ["Priority"] = new JObject
                        {
                            ["1"] = "Critical",
                            ["2"] = "High",
                            ["3"] = "Medium",
                            ["4"] = "Low",
                            ["5"] = "Planning"
                        }
                    }
                ),
                ["IssueLinks"] = new JObject(),
                ["Configurations"] = new JObject
                {
                    ["isQueryBased"] = false,
                    ["query"] = "",
                    ["isBatchMigration"] = false,
                    ["batchSize"] = 0,
                    ["isRevisionMigration"] = true

                }
            };

            return mapping.ToString();
        }

        public async Task<List<string>> GetServiceNowTables(string username, string password, string url, string organization)
        {
            var result = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(url) || string.IsNullOrEmpty(organization))
                {
                    Console.WriteLine("Missing required parameters for ServiceNow tables fetch.");
                    return result;
                }

                var baseUrl = url.TrimEnd('/');
                if (!baseUrl.StartsWith("http"))
                {
                    baseUrl = "https://" + baseUrl;
                }

                var tablesUrl = $"{baseUrl}/api/now/table/sys_db_object?sysparm_query=nameSTARTSWITHincident^ORnameSTARTSWITHchange_request^ORnameSTARTSWITHproblem^ORnameSTARTSWITHsc_request&sysparm_limit=20";
                var authString = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{password}"));

                using (var client = new HttpClient())
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authString);

                    var response = await client.GetAsync(tablesUrl);

                    if (response.IsSuccessStatusCode)
                    {
                        var content = await response.Content.ReadAsStringAsync();
                        var tablesData = JsonConvert.DeserializeObject<dynamic>(content);

                        if (tablesData?.result != null)
                        {
                            foreach (var table in tablesData.result)
                            {
                                result.Add(table.name?.ToString() ?? "");
                            }
                        }
                    }
                    else
                    {
                        Console.WriteLine($"Failed to load tables: {response.StatusCode}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading ServiceNow tables: {ex.Message}");
            }
            return result;
        }

        public async Task<List<string>> GetJiraProjects(string url, string username, string apiKey)
        {
            var result = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(username) || string.IsNullOrEmpty(apiKey))
                {
                    Console.WriteLine("Missing required parameters for Jira projects fetch.");
                    return result;
                }

                var baseUrl = url.TrimEnd('/');
                if (!baseUrl.StartsWith("http"))
                {
                    baseUrl = "https://" + baseUrl;
                }

                var projectsUrl = $"{baseUrl}/rest/api/3/project";
                var authString = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{apiKey}"));

                using (var client = new HttpClient())
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authString);

                    var response = await client.GetAsync(projectsUrl);

                    if (response.IsSuccessStatusCode)
                    {
                        var content = await response.Content.ReadAsStringAsync();
                        var jiraProjects = JsonConvert.DeserializeObject<List<dynamic>>(content);

                        foreach (var project in jiraProjects ?? new List<dynamic>())
                        {
                            result.Add(project.key?.ToString() ?? "");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"Failed to load Jira projects: {response.StatusCode}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading Jira projects: {ex.Message}");
            }
            return result;
        }

        private async Task<int> GetServiceNowRecordCount(string baseUrl, string username, string password, string tableName)
        {
            try
            {
                //      var countUrl = $"{baseUrl}/api/now/stats/{tableName}";
                var countUrl = $"{baseUrl}/api/now/stats/{tableName}?sysparm_count=true";
                var authString = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{password}"));

                using (var client = new HttpClient())
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authString);

                    var response = await client.GetAsync(countUrl);

                    if (response.IsSuccessStatusCode)
                    {
                        var content = await response.Content.ReadAsStringAsync();
                        var statsData = JsonConvert.DeserializeObject<dynamic>(content);
                        return statsData?.result?.stats?.count ?? 0;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load tables: {ex.Message}");
            }

            return 0;
        }

        private async Task<int> GetJiraIssueCount(string baseUrl, string username, string apiKey, string projectKey)
        {
            try
            {
                var searchUrl = $"{baseUrl}/rest/api/3/search?jql=project={projectKey}&maxResults=0";
                var authString = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{apiKey}"));

                using (var client = new HttpClient())
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authString);
                    var response = await client.GetAsync(searchUrl);

                    if (response.IsSuccessStatusCode)
                    {
                        var content = await response.Content.ReadAsStringAsync();
                        var searchResult = JsonConvert.DeserializeObject<dynamic>(content);
                        return searchResult?.total ?? 0;
                    }
                }
            }
            catch (Exception ex)
            {
           //     _logger.LogError(ex, $"Error getting issue count for project {projectKey}");
            }

            return 0;
        }

    }
}
