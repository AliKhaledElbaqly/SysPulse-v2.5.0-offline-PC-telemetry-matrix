// Copyright (c) 2026 @AliElbakly (alialbaqly@gmail.com). All rights reserved.
// SysPulse // PC Telemetry Matrix — Read-Only Local NIC Telemetry (IPv4 + IPv6)

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using SysPulse.Models;

namespace SysPulse.Services;

public sealed class NetworkTelemetryService
{
    private long _lastRawRx;
    private long _lastRawTx;
    private DateTime _lastSampleUtc = DateTime.MinValue;
    private string _activeAdapterName = "Offline / No Active Adapter";
    private bool _initialized;

    public string ActiveAdapterName => _activeAdapterName;

    public void SampleAndUpdate(PersistedState state, DateTime bootTimeUtc)
    {
        var (adapterName, rxBytes, txBytes) = ReadActiveAdapterCounters();
        if (!string.IsNullOrWhiteSpace(adapterName))
        {
            _activeAdapterName = adapterName;
        }

        DateTime nowUtc = DateTime.UtcNow;

        // Match or create current boot session
        string sessionId = bootTimeUtc.ToString("yyyyMMddHHmm");
        var currentSession = state.NetworkSessions.FirstOrDefault(s => s.SessionId == sessionId);
        if (currentSession == null)
        {
            foreach (var old in state.NetworkSessions)
                old.IsCurrent = false;

            currentSession = new NetworkSessionRecord
            {
                SessionId = sessionId,
                BootTimeUtc = bootTimeUtc,
                StartedUtc = bootTimeUtc,
                LastUpdatedUtc = nowUtc,
                AdapterName = _activeAdapterName,
                DownloadBytes = Math.Max(0, rxBytes),
                UploadBytes = Math.Max(0, txBytes),
                PeakMbps = 0,
                IsCurrent = true
            };

            state.NetworkSessions.Insert(0, currentSession);
            if (state.NetworkSessions.Count > 25)
                state.NetworkSessions.RemoveRange(25, state.NetworkSessions.Count - 25);
        }
        else
        {
            currentSession.IsCurrent = true;
            currentSession.AdapterName = _activeAdapterName;
            currentSession.LastUpdatedUtc = nowUtc;
        }

        if (!_initialized)
        {
            _initialized = true;
            _lastRawRx = rxBytes;
            _lastRawTx = txBytes;
            _lastSampleUtc = nowUtc;

            // Ensure session reflects at least the NIC counter since boot
            if (rxBytes > currentSession.DownloadBytes)
                currentSession.DownloadBytes = rxBytes;
            if (txBytes > currentSession.UploadBytes)
                currentSession.UploadBytes = txBytes;
            return;
        }

        double elapsedSec = (nowUtc - _lastSampleUtc).TotalSeconds;
        if (elapsedSec > 0.2)
        {
            long deltaRx = rxBytes >= _lastRawRx ? rxBytes - _lastRawRx : rxBytes;
            long deltaTx = txBytes >= _lastRawTx ? txBytes - _lastRawTx : txBytes;

            if (deltaRx > 0) currentSession.DownloadBytes = Math.Max(currentSession.DownloadBytes + deltaRx, rxBytes);
            if (deltaTx > 0) currentSession.UploadBytes = Math.Max(currentSession.UploadBytes + deltaTx, txBytes);

            double totalDeltaBits = (deltaRx + deltaTx) * 8.0;
            double mbps = totalDeltaBits / (elapsedSec * 1_000_000.0);
            if (mbps > currentSession.PeakMbps && mbps < 100_000) // sanity bound
            {
                currentSession.PeakMbps = Math.Round(mbps, 1);
            }
        }

        _lastRawRx = rxBytes;
        _lastRawTx = txBytes;
        _lastSampleUtc = nowUtc;
    }

    public List<NetworkSessionRecord> GetLastThreeSessions(PersistedState state)
    {
        return state.NetworkSessions
            .OrderByDescending(s => s.StartedUtc)
            .Take(3)
            .ToList();
    }

    private static (string AdapterName, long RxBytes, long TxBytes) ReadActiveAdapterCounters()
    {
        try
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .ToList();

            if (interfaces.Count == 0)
                return ("No Active Network Adapter", 0, 0);

            // Prefer primary physical Ethernet / Wi-Fi with the highest cumulative IPv4+IPv6 bytes
            var ranked = interfaces
                .Select(nic =>
                {
                    var stats = nic.GetIPStatistics();
                    long total = stats.BytesReceived + stats.BytesSent;
                    bool isVirtual = nic.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("Pseudo", StringComparison.OrdinalIgnoreCase) ||
                                     nic.Description.Contains("WSL", StringComparison.OrdinalIgnoreCase);
                    return (nic, stats, total, isVirtual);
                })
                .OrderBy(x => x.isVirtual ? 1 : 0)
                .ThenByDescending(x => x.total)
                .ToList();

            var primary = ranked[0];
            long totalRx = ranked.Where(x => !x.isVirtual).Sum(x => x.stats.BytesReceived);
            long totalTx = ranked.Where(x => !x.isVirtual).Sum(x => x.stats.BytesSent);

            if (totalRx == 0 && totalTx == 0)
            {
                totalRx = primary.stats.BytesReceived;
                totalTx = primary.stats.BytesSent;
            }

            return (primary.nic.Description, totalRx, totalTx);
        }
        catch
        {
            return ("Network Interface", 0, 0);
        }
    }
}
