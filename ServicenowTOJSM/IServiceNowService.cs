using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServiceNow.Application.Interfaces
{
    public interface IServiceNowService
    {
        Task<Dictionary<string, object>> ReadServiceNowContents(object mappingDetails);
        Task<Dictionary<string, object>> ReadServiceNowRelations(object mappingDetails);
    }
}
