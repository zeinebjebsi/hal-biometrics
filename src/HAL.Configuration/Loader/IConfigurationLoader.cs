using System.Threading.Tasks;
using HAL.Configuration.Models;

namespace HAL.Configuration.Loader
{
    public interface IConfigurationLoader
    {
        SdkDefinition Load(string path);
        Task<SdkDefinition> LoadAsync(string path);
        SdkDefinition LoadFromJson(string json);
        bool ValidateConfiguration(SdkDefinition config, out string[] errors);
    }
}
