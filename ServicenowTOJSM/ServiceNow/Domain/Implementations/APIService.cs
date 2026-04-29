using Models.Common;
using Models.Loggers;
using Models.ServiceNow;
using Newtonsoft.Json;
using ServiceNow.Domain.Interfaces;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Attachment = Models.ServiceNow.Attachment;

namespace ServiceNow.Domain.Implementations
{
    public class APIService : IAPIService
    {
        private Credentials credentials;
        private ILogger logger;
        public APIService(Credentials _credentials, ILogger _logger)
        {
            credentials = _credentials;
            logger = _logger;
        }
        public async Task<string> GetAsync(string api)
        {
            string responseString = string.Empty;
            try
            {
                using (var client = new HttpClient())
                {
                    client.DefaultRequestHeaders.Accept.Clear();
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(string.Format("{0}:{1}", credentials.source_username, credentials.source_password))));
                    client.Timeout = TimeSpan.FromMinutes(15);
                    client.MaxResponseContentBufferSize = int.MaxValue;
                    HttpRequestMessage Request = new HttpRequestMessage(new HttpMethod("GET"), api);
                    try
                    {
                        HttpResponseMessage response = await client.SendAsync(Request);
                        response.EnsureSuccessStatusCode();
                        responseString = await response.Content.ReadAsStringAsync();
                    }
                    catch (Exception ex)
                    {
                        logger.LogException(ex, api);
                        responseString = ex.Message;
                    }
                }
                return responseString;
            }
            catch (Exception ex)
            {
                logger.LogException(ex, api);
                responseString = ex.Message;
            }
            return responseString;
        }
        public Dictionary<string, byte[]> DownloadFile(List<Attachment> attachment, string sourceProjectId, ref Dictionary<string, string> imageAttachments, ref List<Dictionary<string, object>> sourceFields)
        {
            Dictionary<string, byte[]> attachementsDict = new Dictionary<string, byte[]>();
            try
            {
                foreach (var att in attachment)
                {
                    try
                    {
                        if (imageAttachments.ContainsKey(att.sys_id)) imageAttachments.Remove(att.sys_id);
                        string url = att.download_link;
                        string fileName = att.file_name.Split('.').First() + ";" + att.sys_id + "." + att.file_name.Split('.').Last();

                        var fileBytes = DownloadAttachment(url);
                        if (fileBytes != null && fileBytes.Length > 0)
                        {
                            attachementsDict.Add(fileName, fileBytes);
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogException(ex, JsonConvert.SerializeObject(attachment), sourceProjectId, JsonConvert.SerializeObject(imageAttachments));
                    }
                }
                if (imageAttachments != null && imageAttachments.Count > 0)
                {
                    foreach (var att in imageAttachments)
                    {
                        Attachment? imageAttachment = attachment.SingleOrDefault(x => x.sys_id == att.Key);
                        if (imageAttachment != null)
                        {
                            string url = imageAttachment.download_link;
                            var fileBytes = DownloadAttachment(url);
                            if (fileBytes != null && fileBytes.Length > 0)
                            {
                                attachementsDict.Add(imageAttachment.file_name.Split('.').First() + ";" + imageAttachment.sys_id + "." + imageAttachment.file_name.Split('.').Last(), fileBytes);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex, JsonConvert.SerializeObject(attachment), sourceProjectId, JsonConvert.SerializeObject(imageAttachments));
            }
            return attachementsDict;
        }
        private byte[] DownloadAttachment(string url)
        {
            byte[]? attachmentBytes = null;
            const int maxRetries = 3;
            int retryCount = 0;
            HttpClient httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{credentials.source_username}:{credentials.source_password}"))
            );
            httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            while (retryCount < maxRetries)
            {
                try
                {
                    long totalBytes = -1;
                    long totalRead = 0;
                    bool isMoreToRead = true;
                    using (var memoryStream = new MemoryStream())
                    {
                        while (isMoreToRead)
                        {
                            using (var requestMessage = new HttpRequestMessage(HttpMethod.Get, url))
                            {
                                using (var response = httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                                {
                                    response.EnsureSuccessStatusCode();
                                    using (var contentStream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                                    {
                                        var buffer = new byte[1024 * 1024];
                                        int read;
                                        while ((read = contentStream.ReadAsync(buffer, 0, buffer.Length).GetAwaiter().GetResult()) > 0)
                                        {
                                            memoryStream.WriteAsync(buffer, 0, read).GetAwaiter().GetResult();
                                            totalRead += read;
                                        }
                                    }
                                }
                            }
                            if (totalRead >= totalBytes)
                            {
                                isMoreToRead = false;
                            }
                        }
                        attachmentBytes = memoryStream.ToArray();
                    }
                    break;
                }
                catch (HttpRequestException e) when (retryCount < maxRetries)
                {
                    retryCount++;
                    logger.LogMethod($"Error occurred: {e.Message}. Retrying {retryCount}/{maxRetries}... URL: {url}");
                    Task.Delay(2000).GetAwaiter().GetResult();
                }
                catch (Exception ex) when (ex.Message.Contains("The response ended prematurely") && retryCount < maxRetries)
                {
                    if (ex.Message.Contains("The response ended prematurely") && retryCount < maxRetries)
                    {
                        retryCount++;
                        logger.LogMethod($"Error occurred: {ex.Message}. Retrying {retryCount}/{maxRetries}... URL: {url}");
                        Task.Delay(2000).GetAwaiter().GetResult();
                    }
                }
                catch (Exception ex)
                {
                    retryCount++;
                    logger.LogException(ex, url);
                }
            }
            if (attachmentBytes == null)
            {
                logger.LogMethod($"Failed to download the media after multiple attempts. URL: {url}");
            }
            return attachmentBytes ?? Array.Empty<byte>();
        }
    }
}
