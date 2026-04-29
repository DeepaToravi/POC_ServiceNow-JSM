using Newtonsoft.Json;
using Models.Common;
using Models.Loggers;
using ServiceNow.Application.Interfaces;
using ServiceNow.Domain.Interfaces;
using Models.Constants;
using Newtonsoft.Json.Linq;
using Models.ServiceNow;
using System.Reflection;
using System.Text.RegularExpressions;
using ServiceNow.Domain.Implementations;
using Attachment = Models.ServiceNow.Attachment;
using System.Threading.Tasks;

namespace ServiceNow.Application.Implementation
{
    public class ServiceNowService : IServiceNowService
    {
        private Credentials credentials;
        private readonly string environmentPath;
        public IAPIService apiService;
        private ILogger logger;
        private SourceDestinationDetails sourceDestinationDetails;
        public ServiceNowService(Credentials _credentials, string _hostenvironment, ILogger _logger, SourceDestinationDetails _sourceDestinationDetails)
        {
            environmentPath = _hostenvironment;
            credentials = _credentials;
            logger = _logger;
            apiService = new APIService(credentials, logger);
            sourceDestinationDetails = _sourceDestinationDetails;
        }
        public async Task<Dictionary<string, object>> ReadServiceNowRelations(object mappingDetails)
        {
            Dictionary<string, object> ServiceNowRelationsDict = new Dictionary<string, object>();
            try
            {
                CreatedItemsModel createdItems = new CreatedItemsModel();
                createdItems.WorkItems = new List<CreatedWorkItem>();
                var serviceNowOrg = credentials.source_organization;
                var destinationOrg = credentials.dest_organization;
                string CreatedItemsFilepath = Path.Combine(environmentPath, Constatnts.Paths.CreatedItemsFileName);
                if (!File.Exists(CreatedItemsFilepath))
                {
                    File.Create(CreatedItemsFilepath).Close();
                }
                else
                {
                    string createdItemsString = File.ReadAllText(CreatedItemsFilepath);
                    if (!string.IsNullOrEmpty(createdItemsString))
                    {
                        var tempCreated = JsonConvert.DeserializeObject<CreatedItemsModel>(createdItemsString);
                        if (tempCreated != null) createdItems = tempCreated;
                    }
                }
                JObject? mappingJson = null;
                Tasks allTasks = new Tasks();
                allTasks.result = new();
                Dictionary<string, string> taskLinks = new Dictionary<string, string>();
                if (mappingDetails != null && !string.IsNullOrEmpty(mappingDetails.ToString()))
                {
                    var mappingDetailsString = mappingDetails.ToString();
                    if (!string.IsNullOrEmpty(mappingDetailsString))
                    {
                        var tempMapping = JsonConvert.DeserializeObject<JObject>(mappingDetailsString);
                        if (tempMapping != null) mappingJson = tempMapping;
                    }
                }
                if (mappingJson != null)
                {
                    if (!Directory.Exists(Path.Combine(environmentPath, Constatnts.Paths.MappingJsonFolder)))
                    {
                        Directory.CreateDirectory(Path.Combine(environmentPath, Constatnts.Paths.MappingJsonFolder));
                    }
                    System.IO.File.WriteAllText(Path.Combine(environmentPath, Constatnts.Paths.MappingJsonFolder, string.Concat(serviceNowOrg, "_", sourceDestinationDetails.sourceProjectId, "_", destinationOrg, "_", sourceDestinationDetails.destinationProjectId, "_", Constatnts.Paths.MappingJsonFileName)), mappingDetails.ToString());
                    if (mappingJson["IssueLinks"] != null && mappingJson["IssueLinks"].Type != JTokenType.Null)
                        taskLinks = mappingJson["IssueLinks"].ToObject<Dictionary<string, string>>() ?? new Dictionary<string, string>();
                    Dictionary<string, string> wiArray = null;
                    if (mappingJson["IssueTypeRelations"] != null && mappingJson["IssueTypeRelations"].Type != JTokenType.Null)
                        wiArray = JsonConvert.DeserializeObject<Dictionary<string, string>>(mappingJson["IssueTypeRelations"].ToString());
                    Configurations configurations = null;
                    if (mappingJson["Configurations"] != null && mappingJson["Configurations"].Type != JTokenType.Null)
                        configurations = JsonConvert.DeserializeObject<Configurations>(mappingJson["Configurations"].ToString());
                    if (configurations != null && configurations.isQueryBased)
                    {
                        string tasksListUrl = credentials.source_url + $"api/now/table/incident?sysparm_display_value=all&sysparm_query={configurations.query}";
                        var taskListResponse = await apiService.GetAsync(tasksListUrl);
                        if (!string.IsNullOrEmpty(taskListResponse))
                        {
                            allTasks = JsonConvert.DeserializeObject<Tasks>(taskListResponse);
                        }
                    }
                    else
                    {
                        JArray WIObject = new JArray();
                        Tasks currentTasks = new Tasks();
                        foreach (string wi in wiArray.Keys)
                        {
                            currentTasks = new Tasks();
                            string tasksListUrl = credentials.source_url + $"api/now/table/{wi}?sysparm_display_value=all";
                            var taskListResponse = await apiService.GetAsync(tasksListUrl);
                            if (!string.IsNullOrEmpty(taskListResponse))
                            {
                                currentTasks = JsonConvert.DeserializeObject<Tasks>(taskListResponse);
                                allTasks.result.AddRange(currentTasks.result);
                            }
                        }
                    }
                    Dictionary<string, TaskItems> taskObj = new Dictionary<string, TaskItems>();
                    List<string> relationsList = new List<string>()
                    {
                        "parent_incident","caused_by","rfc","problem_id"
                    };
                    foreach (var task in allTasks.result)
                    {
                        taskObj = new Dictionary<string, TaskItems>();
                        task.Keys.ToList().ForEach(x => taskObj[x] = JsonConvert.DeserializeObject<TaskItems>(JsonConvert.SerializeObject(task[x])));
                        if (createdItems.WorkItems.Any(x => x.SourceId == taskObj["number"].display_value && (x.LinkStatus && x.ParentLinkStatus)))
                        {
                            continue;
                        }
                        CreatedWorkItem createdIssue = new CreatedWorkItem();
                        Dictionary<string, TaskItems> relations = new Dictionary<string, TaskItems>();
                        relations = taskObj.Where(x => relationsList.Contains(x.Key)).ToDictionary();
                        if (relations != null && relations.Count > 0)
                        {
                            Dictionary<string, TaskItems> parentChildRelations = relations.Where(x => x.Key == "parent_incident").ToDictionary();
                            Dictionary<string, TaskItems> otherRelations = relations.Where(x => x.Key != "parent_incident").ToDictionary();
                            try
                            {
                                createdIssue = createdItems.WorkItems.SingleOrDefault(x => x.SourceId == taskObj["number"].display_value);
                                if (createdIssue?.LinkStatus != null && createdIssue?.LinkStatus == false)
                                {
                                    List<SourceRelationMap> sourceRelationMapList = new List<SourceRelationMap>();
                                    if (relations != null && relations.Count > 0)
                                    {
                                        foreach (var rel in relations)
                                        {
                                            if (!string.IsNullOrEmpty(rel.Value.value) && !string.IsNullOrEmpty(rel.Value.display_value) && !string.IsNullOrEmpty(rel.Value.link))
                                            {
                                                var relationtype = rel.Key;
                                                SourceRelationMap sourceRelationMap = new SourceRelationMap();
                                                if (taskLinks.ContainsKey(relationtype.ToString()))
                                                {
                                                    string fromTicketNo = taskObj["number"].display_value;
                                                    string toTicketNo = rel.Value.display_value;
                                                    if (createdItems.WorkItems.Any(x => x.SourceId == fromTicketNo))
                                                    {
                                                        var sourceIssueId = createdItems.WorkItems.Where(x => x.SourceId == fromTicketNo).FirstOrDefault().DestinationId;
                                                        var sourceIssueLinkId = createdItems.WorkItems.Where(x => x.SourceId == toTicketNo).FirstOrDefault().DestinationId;
                                                        sourceRelationMap.FromIssue = sourceIssueId;
                                                        sourceRelationMap.ToIssue = sourceIssueLinkId;
                                                        sourceRelationMap.RelationType = taskLinks[relationtype.ToString()];
                                                        sourceRelationMapList.Add(sourceRelationMap);
                                                    }
                                                }
                                                if (sourceRelationMapList != null && sourceRelationMapList.Count > 0)
                                                {
                                                    Dictionary<string, object> relationMaps = new Dictionary<string, object>();
                                                    if (ServiceNowRelationsDict.ContainsKey(taskObj["number"].display_value))
                                                    {
                                                        relationMaps = JsonConvert.DeserializeObject<Dictionary<string, object>>(JsonConvert.SerializeObject(ServiceNowRelationsDict[taskObj["number"].display_value]));
                                                    }
                                                    relationMaps["relations"] = sourceRelationMapList;
                                                    ServiceNowRelationsDict[taskObj["number"].display_value] = relationMaps;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                logger.LogException(ex, sourceDestinationDetails.sourceProjectId, sourceDestinationDetails.sourceProjectName, sourceDestinationDetails.destinationProjectId, sourceDestinationDetails.destinationProjectName, JsonConvert.SerializeObject(mappingDetails));
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex, sourceDestinationDetails.sourceProjectId, sourceDestinationDetails.sourceProjectName, sourceDestinationDetails.destinationProjectId, sourceDestinationDetails.destinationProjectName, JsonConvert.SerializeObject(mappingDetails));
            }
            return ServiceNowRelationsDict;
        }
        public async Task<Dictionary<string, object>> ReadServiceNowContents(object mappingDetails)
        {
            Dictionary<string, object> fields = new Dictionary<string, object>();
            int tasksCount = 0;
            try
            {
                #region Initialization
                //Object Initialization
                CreatedItemsModel createdItems = new CreatedItemsModel();
                createdItems.WorkItems = new List<CreatedWorkItem>();
                List<string> subtasks = new List<string>();
                var serviceNowOrg = credentials.source_organization;
                var destinationOrg = credentials.dest_organization;
                string CreatedItemsFilepath = Path.Combine(environmentPath, Constatnts.Paths.CreatedItemsFileName);
                if (!File.Exists(CreatedItemsFilepath))
                {
                    File.Create(CreatedItemsFilepath).Close();
                }
                else
                {
                    string createdItemsString = File.ReadAllText(CreatedItemsFilepath);
                    if (!string.IsNullOrEmpty(createdItemsString))
                    {
                        createdItems = JsonConvert.DeserializeObject<CreatedItemsModel>(createdItemsString);
                    }
                }
                Dictionary<string, List<Dictionary<string, object>>> sourceFieldsDict = new Dictionary<string, List<Dictionary<string, object>>>();
                Dictionary<string, Dictionary<string, byte[]>> sourceAttachmentsDict = new Dictionary<string, Dictionary<string, byte[]>>();
                Dictionary<string, string> imageAttachments = new Dictionary<string, string>();
                #endregion
                Dictionary<string, string> characters = new Dictionary<string, string>();
                JObject mappingJson = null;
                if (mappingDetails != null)
                {
                    mappingJson = new JObject();
                    mappingJson = JsonConvert.DeserializeObject<JObject>(mappingDetails.ToString());
                }
                if (mappingJson != null)
                {
                    if (!Directory.Exists(Path.Combine(environmentPath, Constatnts.Paths.MappingJsonFolder)))
                    {
                        Directory.CreateDirectory(Path.Combine(environmentPath, Constatnts.Paths.MappingJsonFolder));
                    }
                    File.WriteAllText(Path.Combine(environmentPath, Constatnts.Paths.MappingJsonFolder, string.Concat(serviceNowOrg, "_", sourceDestinationDetails.sourceProjectId, "_", destinationOrg, "_", sourceDestinationDetails.destinationProjectId, "_", Constatnts.Paths.MappingJsonFileName)), mappingDetails.ToString());
                    JObject valueMappings = new JObject();
                    JObject datatypeMapping = new JObject();
                    JObject hierarchyTypeMappings = new JObject();
                    var datatypeMappingJson = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), Constatnts.ServiceNow.DataTypeMappings));
                    if (datatypeMappingJson != null)
                    {
                        datatypeMapping = JsonConvert.DeserializeObject<JObject>(datatypeMappingJson);
                    }
                    var ch = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), Constatnts.Redmine.CharactersFileName));
                    var jObject = JsonConvert.DeserializeObject<JObject>(ch);
                    characters = JsonConvert.DeserializeObject<Dictionary<string, string>>(jObject["characters"].ToString());
                    Dictionary<string, string> wiLinks = mappingJson["IssueLinks"].ToObject<Dictionary<string, string>>();
                    Configurations configurations = JsonConvert.DeserializeObject<Configurations>(mappingJson["Configurations"].ToString());
                    JArray wiArray = JArray.Parse(mappingJson["IssueType"].ToString());
                    Tasks allTasks = new Tasks();
                    allTasks.result = new();
                    if (configurations.isQueryBased)
                    {
                        JArray WIObject = new JArray();
                        wiArray.Children();
                        Tasks currentTasks = new Tasks();
                        foreach (JObject wi in wiArray.Children())
                        {
                            currentTasks = new Tasks();
                            if (wi.ContainsKey("SourceWIType") && wi["SourceWIType"].ToString() != null)
                            {
                                //              string tasksListUrl = credentials.source_url + $"api/now/table/{wi["SourceWIType"].ToString()}?sysparm_display_value=all&sysparm_query={configurations.query}";
                                string tasksListUrl =
                  $"{credentials.source_url.TrimEnd('/')}/api/now/table/{wi["SourceWIType"]}?sysparm_display_value=all";
                                var taskListResponse = await apiService.GetAsync(tasksListUrl);
                                if (!string.IsNullOrEmpty(taskListResponse))
                                {
                                    currentTasks = JsonConvert.DeserializeObject<Tasks>(taskListResponse);
                                    allTasks.result.AddRange(currentTasks.result);
                                }
                            }
                        }
                    }
                    else
                    {
                        JArray WIObject = new JArray();
                        wiArray.Children();
                        Tasks currentTasks = new Tasks();
                        foreach (JObject wi in wiArray.Children())
                        {
                            currentTasks = new Tasks();
                            if (wi.ContainsKey("SourceWIType") && wi["SourceWIType"].ToString() != null)
                            {
                                //  string tasksListUrl = credentials.source_url + $"api/now/table/{wi["SourceWIType"].ToString()}?sysparm_display_value=all";
                                string tasksListUrl =
                                    $"{credentials.source_url.TrimEnd('/')}/api/now/table/{wi["SourceWIType"]}?sysparm_display_value=all"; var taskListResponse = await apiService.GetAsync(tasksListUrl);
                                if (!string.IsNullOrEmpty(taskListResponse))
                                {
                                    currentTasks = JsonConvert.DeserializeObject<Tasks>(taskListResponse);
                                    allTasks.result.AddRange(currentTasks.result);
                                }
                            }
                        }
                    }
                    if (allTasks == null && allTasks?.result?.Count == 0)
                    {
                        logger.LogMethod("[W] No Tasks were Found");
                    }
                    else
                    {
                        tasksCount = allTasks.result.Count;
                    }
                    int count = 0;
                    ReadTasks(sourceDestinationDetails.sourceProjectName, allTasks, datatypeMapping, hierarchyTypeMappings, wiArray, sourceDestinationDetails.sourceProjectId, configurations, ref sourceFieldsDict, ref sourceAttachmentsDict, ref imageAttachments, mappingJson, createdItems);
                }
                fields["sourceFields"] = sourceFieldsDict;
                fields["sourceAttachments"] = sourceAttachmentsDict;
                fields["characters"] = characters;
            }
            catch (Exception ex)
            {
                logger.LogException(ex, JsonConvert.SerializeObject(mappingDetails));
            }

            return fields;
        }

        private void ReadTasks(string sourceProjectName, Tasks allTasks, JObject datatypeMapping, JObject hierarchyTypeMappings, JArray wiArray, string sourceProjectId, Configurations configurations, ref Dictionary<string, List<Dictionary<string, object>>> sourceFieldsDict, ref Dictionary<string, Dictionary<string, byte[]>> sourceAttachmentsDict, ref Dictionary<string, string> imageAttachments, JObject mappingJson, CreatedItemsModel? createdItems)
        {
            List<Dictionary<string, object>> sourceFields = new List<Dictionary<string, object>>();
            Dictionary<string, string> dictfields = new Dictionary<string, string>();
            JObject WIObject = new JObject();
            List<string> descriptiveFields = new List<string>();
            try
            {
                int count = 0;
                Users users = new Users();
                string userUrl =
                    $"{credentials.source_url.TrimEnd('/')}/api/now/table/sys_user";
                var userListResponse = apiService.GetAsync(userUrl).GetAwaiter().GetResult();

                if (userListResponse != null)
                {
                    users = JsonConvert.DeserializeObject<Users>(userListResponse);
                }
                Attachments attachments = new Attachments();
                attachments.result = new();
                string attachmentsUrl =
    $"{credentials.source_url.TrimEnd('/')}/api/now/attachment";
                //       string attachmentsUrl = $"{"credentials.source_url.TrimEnd('/')} api/now/attachment";
                var attachmentsListResponse = apiService.GetAsync(attachmentsUrl).GetAwaiter().GetResult();
                if (attachmentsListResponse != null)
                {
                    attachments = JsonConvert.DeserializeObject<Attachments>(attachmentsListResponse);
                }
                int counter = 0;
                foreach (Dictionary<string, object> task in allTasks.result)
                {
                    if (configurations.isBatchMigration && count == configurations.batchSize)
                    {
                        break;
                    }
                    try
                    {
                        Dictionary<string, TaskItems> taskObj = new Dictionary<string, TaskItems>();
                        task.Keys.ToList().ForEach(x => taskObj[x] = JsonConvert.DeserializeObject<TaskItems>(JsonConvert.SerializeObject(task[x])));
                        bool isTaskCreated = createdItems.WorkItems.Any(x => x.SourceId == taskObj["number"].display_value);
                        //if (isTaskCreated) continue;
                        string taskType = string.Empty;
                        if (taskObj.ContainsKey("sys_class_name"))
                        {
                            taskType = taskObj["sys_class_name"].value;
                        }
                        CreatedWorkItem createdIssue = new CreatedWorkItem();
                        sourceFields = new List<Dictionary<string, object>>();
                        Dictionary<string, string> dictStatus = new Dictionary<string, string>();
                        Dictionary<string, string> dictPriority = new Dictionary<string, string>();
                        WIObject = new JObject();
                        WIObject = wiArray.Children<JObject>().SingleOrDefault(x => x["SourceWIType"].ToString().ToLower() == taskType.ToLower());
                        if (WIObject != null)
                        {
                            dictfields = WIObject["Fields"].ToObject<Dictionary<string, string>>();
                            dictStatus = WIObject["Status"].ToObject<Dictionary<string, string>>();
                            dictPriority = WIObject["Priority"].ToObject<Dictionary<string, string>>();
                            List<string> descriptionAttachments = new List<string>();
                            if (counter == configurations.batchSize && configurations.isBatchMigration)
                            {
                                break;
                            }
                            FieldsInfo serviceNowFieldsInfo = new FieldsInfo();
                            serviceNowFieldsInfo.result = new();
                            serviceNowFieldsInfo.result.fields = new();
                            //   string fieldsInfoURL = credentials.source_url + $"api/now/form_builder/form/{taskObj["sys_class_name"].value}/Default view?addons=fields&include_inactive_fields=true";
                            string fieldsInfoURL =
       $"{credentials.source_url.TrimEnd('/')}/api/now/form_builder/form/{taskObj["sys_class_name"].value}/Default view?addons=fields&include_inactive_fields=true";
                            var fieldsInfoList = apiService.GetAsync(fieldsInfoURL).GetAwaiter().GetResult();

                            if (fieldsInfoList != null)
                            {
                                serviceNowFieldsInfo = JsonConvert.DeserializeObject<FieldsInfo>(fieldsInfoList);
                            }

                            ServiceNowFieldMapping(dictfields, task, taskType, users, taskObj, datatypeMapping, dictStatus, serviceNowFieldsInfo.result.fields, dictPriority, ref sourceFields, ref sourceAttachmentsDict, ref imageAttachments, ref descriptiveFields);

                            if (configurations.isRevisionMigration)
                            {
                                var revisions = GetTaskHistory(taskObj["sys_id"].value);

                                if (revisions != null && revisions.Count > 0)
                                {
                                    if (sourceFields.Count > 0)
                                    {
                                        sourceFields[0]["History"] = revisions;
                                    }
                                }
                            }
                            if (attachments != null && attachments.result != null && attachments.result.Count > 0)
                            {
                                Attachments tempAttacments = new Attachments();
                                tempAttacments.result = new();
                                tempAttacments.result = attachments.result.Where(x => x.table_sys_id == taskObj["sys_id"].value).ToList();
                                Dictionary<string, string> replaceLinks = new Dictionary<string, string>();
                                foreach (var attachment in imageAttachments)
                                {
                                    replaceLinks[attachment.Key] = attachment.Value;
                                }
                                var attachmentsDict = apiService.DownloadFile(tempAttacments.result, sourceProjectId, ref imageAttachments, ref sourceFields);
                                Dictionary<string, byte[]> attachmentsFinalDict = new Dictionary<string, byte[]>();
                                List<Field> htmlFields = new List<Field>();
                                htmlFields = serviceNowFieldsInfo.result.fields.Where(x => x.type.ToLower() == "html").ToList();
                                if (attachmentsDict != null && attachmentsDict.Count > 0)
                                {
                                    if (htmlFields != null && htmlFields.Count > 0)
                                    {
                                        foreach (var fields in sourceFields)
                                        {
                                            foreach (var htmlField in htmlFields)
                                            {
                                                if (fields.ContainsKey(htmlField.name))
                                                {
                                                    string htmlFieldData = fields[htmlField.name].ToString();
                                                    htmlFieldData = ReplaceAttachments(attachmentsDict.Keys.ToList(), htmlFieldData, replaceLinks);
                                                    fields[htmlField.name] = htmlFieldData;
                                                }
                                            }
                                        }
                                    }
                                    foreach (var attach in attachmentsDict)
                                    {
                                        string[] fileNameSplit = attach.Key.Split('.');
                                        string fileContentId = fileNameSplit[0].Split(';')[1];
                                        string actualFileName = attach.Key.Replace($";{fileContentId}", string.Empty);
                                        attachmentsFinalDict[actualFileName] = attach.Value;
                                    }
                                    sourceAttachmentsDict.Add(taskObj["number"].value, attachmentsFinalDict);
                                }
                            }
                            if (sourceFields != null && sourceFields.Count > 0)
                            {
                                sourceFieldsDict[taskObj["number"].value] = sourceFields;
                                count++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogException(ex, sourceProjectName, JsonConvert.SerializeObject(allTasks), JsonConvert.SerializeObject(datatypeMapping), JsonConvert.SerializeObject(wiArray), sourceProjectId, JsonConvert.SerializeObject(configurations), JsonConvert.SerializeObject(sourceFieldsDict), JsonConvert.SerializeObject(sourceAttachmentsDict), JsonConvert.SerializeObject(mappingJson));
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex, sourceProjectName, JsonConvert.SerializeObject(allTasks), JsonConvert.SerializeObject(datatypeMapping), JsonConvert.SerializeObject(wiArray), sourceProjectId, JsonConvert.SerializeObject(configurations), JsonConvert.SerializeObject(sourceFieldsDict), JsonConvert.SerializeObject(sourceAttachmentsDict), JsonConvert.SerializeObject(mappingJson));
            }
        }

        private string ReplaceAttachments(List<string> fileNames, string comment, Dictionary<string, string> replaceLinks)
        {
            foreach (string fileName in fileNames)
            {
                string[] fileNameSplit = fileName.Split('.');
                string fileContentId = fileNameSplit[0].Split(';')[1];
                string actualFileName = fileName.Replace($";{fileContentId}", string.Empty);
                string link = replaceLinks != null && replaceLinks.ContainsKey(fileContentId) ? replaceLinks[fileContentId] : string.Empty;
                if (!string.IsNullOrEmpty(link))
                {
                    string imgPattern = $@"<img\s+[^>]*src=\""[^\""]*[^\""]*\""(?:\s+[^>]*alt=\""[^\""]*\"")?(?:\s+[^>]*width=\""[^\""]*\"")?(?:\s+[^>]*height=\""[^\""]*\"")?[^>]*>";
                    string videoPattern = $@"<video\s+[^>]*src=\""[^\""]*[^\""]*\""(?:\s+[^>]*controls=\""[^\""]*\"")?(?:\s+[^>]*width=\""[^\""]*\"")?(?:\s+[^>]*height=\""[^\""]*\"")?[^>]*>[^<]*</video>";
                    comment = Regex.Replace(comment, imgPattern, match =>
                    {
                        return $"<img src=\"{actualFileName}\" alt=\"{actualFileName}\"/>";
                    });

                    comment = Regex.Replace(comment, videoPattern, match =>
                    {
                        return $"<a href=\"{actualFileName}\">{actualFileName}</a>";
                    });
                }
            }
            return comment;
        }
        private double ConvertToHours(string time)
        {
            double totalHours = 0;

            // Split the time string into components
            string[] timeComponents = time.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < timeComponents.Length; i += 2)
            {
                int value = int.Parse(timeComponents[i]);
                string unit = timeComponents[i + 1].ToLower();

                switch (unit)
                {
                    case "days":
                    case "day":
                        totalHours += value * 8; // 1 day = 8 business hours
                        break;
                    case "hours":
                    case "hour":
                        totalHours += value; // 1 hour = 1 hour
                        break;
                    case "minutes":
                    case "minute":
                        totalHours += value / 60.0; // 60 minutes = 1 hour
                        break;
                    case "seconds":
                    case "second":
                        totalHours += value / 3600.0; // 3600 seconds = 1 hour
                        break;
                }
            }
            return totalHours;
        }
        private void ServiceNowFieldMapping(Dictionary<string, string>? dictfields, Dictionary<string, object> taskFields, string taskType,
            Users users, Dictionary<string, TaskItems> task, JObject datatypeMapping, Dictionary<string, string>? dictStatus, List<Field> fieldsInfo,
            Dictionary<string, string>? dictPriority, ref List<Dictionary<string, object>> sourceFields,
            ref Dictionary<string, Dictionary<string, byte[]>> sourceAttachmentsDict, ref Dictionary<string, string> imageAttachments, ref List<string> descriptiveFields)
        {
            try
            {
                Dictionary<string, object> currentTaskFields = new Dictionary<string, object>();
                foreach (var field in dictfields)
                {
                    if (taskFields.ContainsKey(field.Key) && taskFields[field.Key] != null)
                    {
                        var value = task[field.Key].display_value;
                        Field fieldInfo = fieldsInfo.SingleOrDefault(x => x.name == field.Key);
                        if (fieldInfo != null)
                        {
                            string fieldDatatype = datatypeMapping.ContainsKey(fieldInfo.type) ? datatypeMapping.GetValue(fieldInfo.type).ToString() : null;
                            fieldDatatype = field.Key.ToLower() == "description" ? "description" : fieldDatatype;
                            if (!string.IsNullOrEmpty(fieldDatatype) && !string.IsNullOrEmpty(value) && value != "UNKNOWN")
                            {
                                switch (fieldDatatype.ToLower())
                                {
                                    case "datetime":
                                        currentTaskFields.Add(field.Key, Convert.ToDateTime(value.ToString()));
                                        break;
                                    case "description":
                                        currentTaskFields.Add(field.Key, "<div>" + value.ToString() + "</div>");
                                        break;
                                    case "html":
                                        Dictionary<string, string> imageLinks = ExtractMediaLinks(value);
                                        if (imageLinks != null && imageLinks.Count > 0)
                                        {
                                            foreach (var images in imageLinks)
                                            {
                                                imageAttachments[images.Key] = images.Value;
                                            }
                                        }
                                        currentTaskFields.Add(field.Key, value);
                                        break;
                                    case "multiselect":
                                        List<string> multiselectVal = new List<string>();
                                        if (fieldInfo.reference == "sys_user")
                                        {
                                            multiselectVal.AddRange(task[field.Key].display_value.Split(',').ToList());
                                        }
                                        else
                                        {
                                            multiselectVal.AddRange(task[field.Key].value.Split(',').ToList());
                                        }
                                        if (multiselectVal != null && multiselectVal.Count > 0)
                                            currentTaskFields.Add(field.Key, string.Join(';', multiselectVal));
                                        break;
                                    case "reference":
                                        string currentFieldVal = string.Empty;
                                        if (fieldInfo.reference == "sys_user")
                                        {
                                            string currentFieldUser = task[field.Key].value;
                                            if (!string.IsNullOrEmpty(currentFieldUser))
                                            {
                                                currentFieldVal = users.result.SingleOrDefault(x => x.sys_id == currentFieldUser)?.email;
                                            }
                                        }
                                        if (!string.IsNullOrEmpty(currentFieldVal))
                                            currentTaskFields.Add(field.Key, currentFieldVal);
                                        break;
                                    case "boolean":
                                        bool fieldVal = value.ToString() == "True" || value.ToString() == "true";
                                        currentTaskFields.Add(field.Key, fieldVal);
                                        break;
                                    case "duration":
                                        if (!string.IsNullOrEmpty(value))
                                        {
                                            double convertedHours = ConvertToHours(value);
                                            currentTaskFields.Add(field.Key, convertedHours);
                                        }
                                        break;
                                    case "attachment":
                                        break;
                                    default:
                                        currentTaskFields.Add(field.Key, value);
                                        break;
                                }
                            }
                        }
                    }
                }
                Comments allComments = new Comments();
                allComments.result = new();
                //       string commentsListUrl = credentials.source_url + $"api/now/table/sys_journal_field?sysparm_query=element_id={task["sys_id"].display_value}^element=comments";
                string commentsListUrl =
           $"{credentials.source_url.TrimEnd('/')}/api/now/table/sys_journal_field?sysparm_query=element_id={task["sys_id"].display_value}^element=comments";
                var commentsListResponse = apiService.GetAsync(commentsListUrl).GetAwaiter().GetResult();
                if (commentsListResponse != null)
                {
                    var commentsList = JsonConvert.DeserializeObject<Comments>(commentsListResponse);
                    allComments.result.AddRange(commentsList.result.Where(x => !string.IsNullOrEmpty(x.value)).OrderBy(x => x.sys_created_on).ToList());
                }
                List<string> modifiedComments = new List<string>();
                allComments.result.ForEach(x => modifiedComments.Add("<div>" + x.value + "</div>"));
                if (modifiedComments != null && modifiedComments.Count > 0)
                {
                    currentTaskFields.Add("Comments", modifiedComments);
                }
                if (currentTaskFields != null && currentTaskFields.Count > 0)
                {
                    currentTaskFields["project"] = sourceDestinationDetails.sourceProjectName;
                    currentTaskFields["issueType"] = taskType;
                    sourceFields.Add(currentTaskFields);
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex, JsonConvert.SerializeObject(dictfields), JsonConvert.SerializeObject(taskFields), JsonConvert.SerializeObject(users), JsonConvert.SerializeObject(task), JsonConvert.SerializeObject(dictStatus), JsonConvert.SerializeObject(fieldsInfo), JsonConvert.SerializeObject(dictPriority), JsonConvert.SerializeObject(sourceFields));
            }
        }
        public Dictionary<string, string> ExtractMediaLinks(string htmlContent)
        {
            Dictionary<string, string> mediaLinks = new Dictionary<string, string>();

            // Regex patterns to match img and video tags
            string imgPattern = @"<img[^>]*src=\""([^\""]*)\""(?:[^>]*alt=\""([^\""]*)\"")?";
            string videoPattern = @"<video[^>]*src=\""([^\""]*)\""(?:[^>]*)?>";

            // Match img tags
            foreach (Match match in Regex.Matches(htmlContent, imgPattern))
            {
                string src = match.Groups[1].Value;
                htmlContent = htmlContent.Replace(src, src.Split("&#61;").Last());
                if (!mediaLinks.ContainsKey(src))
                {
                    mediaLinks[src.Split("&#61;").Last()] = src;
                }
            }

            // Match video tags
            foreach (Match match in Regex.Matches(htmlContent, videoPattern))
            {
                string src = match.Groups[1].Value;
                htmlContent = htmlContent.Replace(src, src.Split("&#61;").Last());
                if (!mediaLinks.ContainsKey(src))
                {
                    mediaLinks[src.Split("&#61;").Last()] = src;
                }
            }

            return mediaLinks;
        }


        private List<Dictionary<string, object>> GetTaskHistory(string sysId)
        {
            List<Dictionary<string, object>> revisions = new();

            try
            {
                string historyUrl =
                    $"{credentials.source_url.TrimEnd('/')}/api/now/table/sys_audit?sysparm_query=documentkey={sysId}";

                var response = apiService.GetAsync(historyUrl).GetAwaiter().GetResult();

                if (!string.IsNullOrEmpty(response))
                {
                    JObject auditData = JsonConvert.DeserializeObject<JObject>(response);

                    if (auditData["result"] != null)
                    {
                        foreach (var item in auditData["result"])
                        {
                            revisions.Add(new Dictionary<string, object>
                            {
                                ["FieldName"] = item["fieldname"]?.ToString(),
                                ["OldValue"] = item["oldvalue"]?.ToString(),
                                ["NewValue"] = item["newvalue"]?.ToString(),
                                ["UpdatedBy"] = item["user"]?.ToString(),
                                ["UpdatedOn"] = item["sys_created_on"]?.ToString()
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex);
            }

            return revisions;
        }


    }

}




