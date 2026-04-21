using System;
using System.Collections.Generic;

namespace HAL.Kernel
{
    /// <summary>
    /// Connection type for device communication.
    /// </summary>
    public enum ConnectionType
    {
        /// <summary>Unknown or unspecified connection type.</summary>
        Unknown = 0,

        /// <summary>TCP/IP network connection.</summary>
        TcpIp,

        /// <summary>UDP network connection.</summary>
        Udp,

        /// <summary>Serial port (RS232/RS485) connection.</summary>
        Serial,

        /// <summary>USB connection.</summary>
        Usb,

        /// <summary>Bluetooth connection.</summary>
        Bluetooth,

        /// <summary>RTSP video stream connection.</summary>
        Rtsp,

        /// <summary>HTTP/HTTPS connection.</summary>
        Http,

        /// <summary>WebSocket connection.</summary>
        WebSocket,

        /// <summary>MQTT broker connection.</summary>
        Mqtt,

        /// <summary>Modbus TCP/RTU connection.</summary>
        Modbus,

        /// <summary>COM interop (ActiveX/OLE).</summary>
        Com
    }

    /// <summary>
    /// Represents the unique identity of a connected device.
    /// Connection-agnostic: supports IP, USB, Serial, RTSP, and other connection types.
    /// </summary>
    public class DeviceIdentity
    {
        /// <summary>
        /// Unique identifier for the device.
        /// </summary>
        public string DeviceId { get; set; }

        /// <summary>
        /// The vendor/manufacturer name of the device.
        /// </summary>
        public string VendorName { get; set; }

        /// <summary>
        /// The connection type used to communicate with this device.
        /// </summary>
        public ConnectionType ConnectionType { get; set; }

        /// <summary>
        /// Connection URI (format depends on ConnectionType).
        /// Examples:
        /// - TCP: "192.168.1.100:4370"
        /// - Serial: "COM3:9600"
        /// - USB: "usb:vid_1234_pid_5678"
        /// - RTSP: "rtsp://192.168.1.100:554/stream"
        /// - HTTP: "https://192.168.1.100/api"
        /// </summary>
        public string ConnectionUri { get; set; }

        /// <summary>
        /// Additional connection parameters.
        /// </summary>
        public Dictionary<string, object> ConnectionParameters { get; set; } = new Dictionary<string, object>();

        #region Backward Compatibility - Network Devices

        /// <summary>
        /// IP address (for network-connected devices).
        /// </summary>
        public string IpAddress
        {
            get
            {
                if (ConnectionType == ConnectionType.TcpIp)
                {
                    var parts = ConnectionUri?.Split(':');
                    return parts?.Length > 0 ? parts[0] : null;
                }
                if (ConnectionType == ConnectionType.Http)
                {
                    // ConnectionUri is a full URL like "http://192.168.1.25:80"
                    try { return new Uri(ConnectionUri).Host; } catch { }
                    // Fallback: look in parameters
                    if (ConnectionParameters.TryGetValue("Host", out var host)) return host?.ToString();
                }
                return ConnectionParameters.TryGetValue("IpAddress", out var ip) ? ip?.ToString() : null;
            }
            set
            {
                if (ConnectionParameters == null)
                    ConnectionParameters = new Dictionary<string, object>();
                ConnectionParameters["IpAddress"] = value;

                // Update ConnectionUri for TCP connections
                if (ConnectionType == ConnectionType.TcpIp && Port > 0)
                {
                    ConnectionUri = $"{value}:{Port}";
                }
            }
        }

        /// <summary>
        /// Port number (for network-connected devices).
        /// </summary>
        public int Port
        {
            get
            {
                if (ConnectionType == ConnectionType.TcpIp)
                {
                    var parts = ConnectionUri?.Split(':');
                    if (parts?.Length > 1 && int.TryParse(parts[1], out var port))
                        return port;
                }
                if (ConnectionType == ConnectionType.Http)
                {
                    try { return new Uri(ConnectionUri).Port; } catch { }
                }
                if (ConnectionParameters.TryGetValue("Port", out var p))
                {
                    if (p is int portInt) return portInt;
                    if (int.TryParse(p?.ToString(), out var portParsed)) return portParsed;
                }
                return 0;
            }
            set
            {
                if (ConnectionParameters == null)
                    ConnectionParameters = new Dictionary<string, object>();
                ConnectionParameters["Port"] = value;

                // Update ConnectionUri for TCP connections
                if (ConnectionType == ConnectionType.TcpIp && !string.IsNullOrEmpty(IpAddress))
                {
                    ConnectionUri = $"{IpAddress}:{value}";
                }
            }
        }

        #endregion

        #region Serial Port Properties

        /// <summary>
        /// Serial port name (e.g., "COM3").
        /// </summary>
        public string SerialPort
        {
            get => ConnectionParameters.TryGetValue("SerialPort", out var val) ? val?.ToString() : null;
            set
            {
                if (ConnectionParameters == null)
                    ConnectionParameters = new Dictionary<string, object>();
                ConnectionParameters["SerialPort"] = value;
            }
        }

        /// <summary>
        /// Serial baud rate.
        /// </summary>
        public int BaudRate
        {
            get => ConnectionParameters.TryGetValue("BaudRate", out var val) && val is int br ? br : 9600;
            set
            {
                if (ConnectionParameters == null)
                    ConnectionParameters = new Dictionary<string, object>();
                ConnectionParameters["BaudRate"] = value;
            }
        }

        #endregion

        #region Factory Methods

        /// <summary>
        /// Creates a device identity for TCP/IP connection.
        /// </summary>
        public static DeviceIdentity CreateTcp(string vendorName, string ipAddress, int port)
        {
            return new DeviceIdentity
            {
                DeviceId = $"{vendorName}_{ipAddress}_{port}",
                VendorName = vendorName,
                ConnectionType = ConnectionType.TcpIp,
                ConnectionUri = $"{ipAddress}:{port}",
                ConnectionParameters = new Dictionary<string, object>
                {
                    { "IpAddress", ipAddress },
                    { "Port", port }
                }
            };
        }

        /// <summary>
        /// Creates a device identity for serial port connection.
        /// </summary>
        public static DeviceIdentity CreateSerial(string vendorName, string portName, int baudRate = 9600)
        {
            return new DeviceIdentity
            {
                DeviceId = $"{vendorName}_{portName}_{baudRate}",
                VendorName = vendorName,
                ConnectionType = ConnectionType.Serial,
                ConnectionUri = $"{portName}:{baudRate}",
                ConnectionParameters = new Dictionary<string, object>
                {
                    { "SerialPort", portName },
                    { "BaudRate", baudRate }
                }
            };
        }

        /// <summary>
        /// Creates a device identity for USB connection.
        /// </summary>
        public static DeviceIdentity CreateUsb(string vendorName, string vendorId, string productId, string serialNumber = null)
        {
            var deviceId = string.IsNullOrEmpty(serialNumber)
                ? $"{vendorName}_usb_{vendorId}_{productId}"
                : $"{vendorName}_usb_{serialNumber}";

            return new DeviceIdentity
            {
                DeviceId = deviceId,
                VendorName = vendorName,
                ConnectionType = ConnectionType.Usb,
                ConnectionUri = $"usb:vid_{vendorId}_pid_{productId}",
                ConnectionParameters = new Dictionary<string, object>
                {
                    { "VendorId", vendorId },
                    { "ProductId", productId },
                    { "SerialNumber", serialNumber }
                }
            };
        }

        /// <summary>
        /// Creates a device identity for RTSP stream connection.
        /// </summary>
        public static DeviceIdentity CreateRtsp(string vendorName, string rtspUri)
        {
            var uri = new Uri(rtspUri);
            return new DeviceIdentity
            {
                DeviceId = $"{vendorName}_{uri.Host}_{uri.Port}",
                VendorName = vendorName,
                ConnectionType = ConnectionType.Rtsp,
                ConnectionUri = rtspUri,
                ConnectionParameters = new Dictionary<string, object>
                {
                    { "Host", uri.Host },
                    { "Port", uri.Port },
                    { "Path", uri.PathAndQuery }
                }
            };
        }

        /// <summary>
        /// Creates a device identity for HTTP/REST API connection.
        /// </summary>
        public static DeviceIdentity CreateHttp(string vendorName, string baseUrl)
        {
            var uri = new Uri(baseUrl);
            return new DeviceIdentity
            {
                DeviceId = $"{vendorName}_{uri.Host}_{uri.Port}",
                VendorName = vendorName,
                ConnectionType = ConnectionType.Http,
                ConnectionUri = baseUrl,
                ConnectionParameters = new Dictionary<string, object>
                {
                    { "BaseUrl", baseUrl },
                    { "Host", uri.Host },
                    { "Port", uri.Port }
                }
            };
        }

        /// <summary>
        /// Creates a device identity from connection parameters (backward compatibility).
        /// </summary>
        public static DeviceIdentity Create(string vendorName, string ipAddress, int port)
        {
            return CreateTcp(vendorName, ipAddress, port);
        }

        #endregion

        public override string ToString() => DeviceId;

        public override bool Equals(object obj)
        {
            return obj is DeviceIdentity other && DeviceId == other.DeviceId;
        }

        public override int GetHashCode()
        {
            return DeviceId?.GetHashCode() ?? 0;
        }
    }
}
