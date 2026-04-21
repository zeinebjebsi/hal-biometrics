using System;
using System.IO;
using System.Threading.Tasks;
using HAL.Configuration.Models;
using HAL.Configuration.Validation;
using Newtonsoft.Json;

namespace HAL.Configuration.Loader
{
    public class JsonConfigurationLoader : IConfigurationLoader
    {
        private readonly JsonSerializerSettings _settings;
        private readonly ConfigurationValidator _validator;

        public JsonConfigurationLoader()
        {
            _settings = new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore,
                MissingMemberHandling = MissingMemberHandling.Ignore
            };
            _validator = new ConfigurationValidator();
        }

        public SdkDefinition Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentNullException(nameof(path));

            if (!File.Exists(path))
                throw new FileNotFoundException($"Configuration file not found: {path}", path);

            var json = File.ReadAllText(path);
            return LoadFromJson(json);
        }

        public async Task<SdkDefinition> LoadAsync(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentNullException(nameof(path));

            if (!File.Exists(path))
                throw new FileNotFoundException($"Configuration file not found: {path}", path);

            using (var reader = new StreamReader(path))
            {
                var json = await reader.ReadToEndAsync();
                return LoadFromJson(json);
            }
        }

        public SdkDefinition LoadFromJson(string json)
        {
            if (string.IsNullOrEmpty(json))
                throw new ArgumentNullException(nameof(json));

            try
            {
                var config = JsonConvert.DeserializeObject<SdkDefinition>(json, _settings);

                if (config == null)
                    throw new InvalidOperationException("Failed to deserialize configuration");

                return config;
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"Invalid JSON configuration: {ex.Message}", ex);
            }
        }

        public bool ValidateConfiguration(SdkDefinition config, out string[] errors)
        {
            return _validator.Validate(config, out errors);
        }
    }
}
