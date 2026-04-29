using Models.ServiceNow;

namespace ServiceNow.Domain.Interfaces
{
    public interface IAPIService
    {
        Dictionary<string, byte[]> DownloadFile(List<Attachment> attachment, string sourceProjectId, ref Dictionary<string, string> imageAttachments, ref List<Dictionary<string, object>> sourceFields);
        Task<string> GetAsync(string api);
    }
}
