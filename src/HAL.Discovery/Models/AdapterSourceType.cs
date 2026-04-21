namespace HAL.Discovery.Models
{
    /// <summary>
    /// Specifies the source type of a discovered adapter.
    /// </summary>
    public enum AdapterSourceType
    {
        /// <summary>
        /// Adapter was discovered from a JSON configuration file.
        /// Uses dynamic adapter with P/Invoke or COM interop.
        /// </summary>
        ConfigurationFile,

        /// <summary>
        /// Adapter was discovered from a compiled type in a loaded assembly.
        /// Uses direct instantiation of the adapter class.
        /// </summary>
        CompiledType,

        /// <summary>
        /// Adapter was discovered from a plugin DLL in the plugins folder.
        /// Supports hot-reload capabilities.
        /// </summary>
        Plugin,

        /// <summary>
        /// Adapter was manually registered via code.
        /// </summary>
        ManualRegistration
    }
}
