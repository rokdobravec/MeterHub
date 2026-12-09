// ============================================================================
// LEGACY CODE - READ ONLY, NOT COMPILED
// This is how the MeterHub collector might have been written around 2012
// for .NET Framework 4.8 as a Windows Service. It does the same job as
// MeterHub.Collector/Worker.cs. See README.md in this folder for the exercise.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Threading;

namespace MeterHub.LegacyCollector
{
    public class CollectorService : ServiceBase
    {
        private Thread _mainThread;
        private bool _running;
        private int _okCount;

        private string _host;
        private int _port;
        private int _meterCount;
        private int _cycleSeconds;
        private string _connectionString;

        public CollectorService()
        {
            ServiceName = "MeterHubCollector";
        }

        protected override void OnStart(string[] args)
        {
            _host = ConfigurationManager.AppSettings["MeterHost"];
            _port = int.Parse(ConfigurationManager.AppSettings["MeterPort"]);
            _meterCount = int.Parse(ConfigurationManager.AppSettings["MeterCount"]);
            _cycleSeconds = int.Parse(ConfigurationManager.AppSettings["CycleSeconds"]);
            _connectionString = ConfigurationManager.ConnectionStrings["MeterHub"].ConnectionString;

            _running = true;
            _mainThread = new Thread(MainLoop);
            _mainThread.Start();
        }

        protected override void OnStop()
        {
            _running = false;
        }

        private void MainLoop()
        {
            while (_running)
            {
                DateTime start = DateTime.Now;
                _okCount = 0;

                // one thread per meter
                List<Thread> threads = new List<Thread>();
                for (int i = 1; i <= _meterCount; i++)
                {
                    uint meterId = (uint)i;
                    Thread t = new Thread(() => ReadMeter(meterId));
                    threads.Add(t);
                    t.Start();
                }

                foreach (Thread t in threads)
                {
                    t.Join();
                }

                Log("Cycle done: " + _okCount + "/" + _meterCount + " meters read in "
                    + (DateTime.Now - start).TotalMilliseconds + " ms");

                Thread.Sleep(_cycleSeconds * 1000);
            }
        }

        private void ReadMeter(uint meterId)
        {
            try
            {
                TcpClient client = new TcpClient();
                client.Connect(_host, _port);
                NetworkStream stream = client.GetStream();

                // request: meter id, big-endian
                byte[] request = BitConverter.GetBytes(meterId);
                if (BitConverter.IsLittleEndian)
                {
                    Array.Reverse(request);
                }
                stream.Write(request, 0, 4);

                // response: 23-byte packet
                byte[] packet = new byte[23];
                stream.Read(packet, 0, 23);
                client.Close();

                if (packet[0] != 0x7E)
                {
                    Log("Meter " + meterId + ": bad start byte");
                    return;
                }

                // meter id (bytes 1-4)
                byte[] idBytes = new byte[4];
                Array.Copy(packet, 1, idBytes, 0, 4);
                if (BitConverter.IsLittleEndian)
                {
                    Array.Reverse(idBytes);
                }
                uint id = BitConverter.ToUInt32(idBytes, 0);
                string serial = "ISK-" + id.ToString("D3");

                // OBIS code (bytes 5-9)
                string obis = packet[5] + "-" + packet[6] + ":" + packet[7] + "." + packet[8] + "." + packet[9];

                // timestamp (bytes 11-18), unix seconds
                byte[] timeBytes = new byte[8];
                Array.Copy(packet, 11, timeBytes, 0, 8);
                if (BitConverter.IsLittleEndian)
                {
                    Array.Reverse(timeBytes);
                }
                long unixTime = BitConverter.ToInt64(timeBytes, 0);
                DateTime timestamp = new DateTime(1970, 1, 1).AddSeconds(unixTime);

                // value in Wh (bytes 19-22)
                uint valueWh = BitConverter.ToUInt32(packet, 19);
                double valueKwh = valueWh / 1000.0;

                SaveReading(serial, obis, timestamp, valueKwh);
                _okCount++;
            }
            catch (Exception)
            {
            }
        }

        private void SaveReading(string serial, string obis, DateTime timestamp, double value)
        {
            SqlConnection connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = "INSERT INTO Readings (MeterSerial, ObisCode, Timestamp, Value) VALUES ('"
                + serial + "', '" + obis + "', '" + timestamp.ToString("yyyy-MM-dd HH:mm:ss") + "', "
                + value + ")";

            SqlCommand command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private void Log(string message)
        {
            Console.WriteLine(DateTime.Now.ToString() + " " + message);
        }
    }
}
