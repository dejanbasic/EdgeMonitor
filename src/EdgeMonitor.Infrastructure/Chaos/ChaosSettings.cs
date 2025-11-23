namespace EdgeMonitor.Infrastructure.Chaos;

public class ChaosSettings
{
    public double LatencyMin { get; set; }
    public double LatencyMax { get; set; }
    public double DropRate { get; set; }
    public bool Enabled => LatencyMax > 0 || DropRate > 0;

    public static ChaosSettings FromEnvironment()
    {
        var settings = new ChaosSettings();
        var latencyEnv = Environment.GetEnvironmentVariable("CHAOS_LATENCY");
        var dropRateEnv = Environment.GetEnvironmentVariable("CHAOS_DROP_RATE");

        if (!string.IsNullOrEmpty(latencyEnv))
        {
            // Parse "1.0-2.0" format
            var parts = latencyEnv.Split('-');
            if (parts.Length == 2 &&
                double.TryParse(parts[0], out var min) &&
                double.TryParse(parts[1], out var max))
            {
                settings.LatencyMin = min;
                settings.LatencyMax = max;
            }
        }

        if (!string.IsNullOrEmpty(dropRateEnv) &&
            double.TryParse(dropRateEnv, out var dropRate))
        {
            settings.DropRate = dropRate;
        }

        return settings;
    }
}
