using System.Collections.Generic;

namespace Models.Common
{
    public class CreatedItemsModel
    {
        public List<CreatedWorkItem> WorkItems { get; set; } = new List<CreatedWorkItem>();
    }

    public class CreatedWorkItem
    {
        public string SourceId { get; set; }
        public string DestinationId { get; set; }
        public bool LinkStatus { get; set; }
        public bool ParentLinkStatus { get; set; }
    }
}
