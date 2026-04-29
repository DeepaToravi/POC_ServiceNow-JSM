using System.Collections.Generic;

namespace Models.ServiceNow
{
    public class Credentials
    {
        public string source_url { get; set; }
        public string source_organization { get; set; }
        public string dest_organization { get; set; }
        public string source_username { get; set; }
        public string source_password { get; set; }
    }

    public class SourceDestinationDetails
    {
        public string sourceProjectId { get; set; }
        public string sourceProjectName { get; set; }
        public string destinationProjectId { get; set; }
        public string destinationProjectName { get; set; }
    }

    public class Configurations
    {
        public bool isQueryBased { get; set; }
        public string query { get; set; }
        public bool isBatchMigration { get; set; }
        public int batchSize { get; set; }
        public bool isRevisionMigration { get; set; }

    }

    public class Tasks
    {
        public List<Dictionary<string, object>> result { get; set; } = new List<Dictionary<string, object>>();
    }

    public class TaskItems
    {
        public string display_value { get; set; }
        public string value { get; set; }
        public string link { get; set; }
    }

    public class User
    {
        public string sys_id { get; set; }
        public string name { get; set; }
        public string email { get; set; }
        public string user_name { get; set; }
    }

    public class Users
    {
        public List<User> result { get; set; } = new List<User>();
    }

    public class Attachment
    {
        public string sys_id { get; set; }
        public string table_name { get; set; }
        public string table_sys_id { get; set; }
        public string file_name { get; set; }
        public string content_type { get; set; }
        public string download_link { get; set; }
        public long size_bytes { get; set; }
    }

    public class Attachments
    {
        public List<Attachment> result { get; set; } = new List<Attachment>();
    }

    public class Comment
    {
        public string value { get; set; }
        public string sys_created_on { get; set; }
        public string element { get; set; }
        public string element_id { get; set; }
    }

    public class Comments
    {
        public List<Comment> result { get; set; } = new List<Comment>();
    }

    public class Field
    {
        public string name { get; set; }
        public string label { get; set; }
        public string type { get; set; }
        public string reference { get; set; }
        public bool mandatory { get; set; }
        public bool read_only { get; set; }
    }

    public class FieldsInfoResult
    {
        public List<Field> fields { get; set; } = new List<Field>();
    }

    public class FieldsInfo
    {
        public FieldsInfoResult result { get; set; } = new FieldsInfoResult();
    }

    public class SourceRelationMap
    {
        public string FromIssue { get; set; }
        public string ToIssue { get; set; }
        public string RelationType { get; set; }
    }
}
