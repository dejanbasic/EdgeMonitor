import { useState, useEffect } from 'react';
import {
  Card,
  CardContent,
  Typography,
  Box,
  Chip,
  Paper,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Divider
} from '@mui/material';
import { LineChart, Line, XAxis, YAxis, CartesianGrid, Tooltip, ResponsiveContainer } from 'recharts';
import type { Device } from '../services/api';
import { deviceApi } from '../services/api';
import { useSignalR } from '../hooks/useSignalR';
import { CommandForm } from './CommandForm';

interface DeviceDetailProps {
  device: Device;
  onCommandSent?: () => void;
}

interface TelemetryData {
  metricName: string;
  value: number;
  unit: string;
  timestamp: string;
}

interface ChartDataPoint {
  timestamp: string;
  [key: string]: number | string;
}

interface MetricInfo {
  name: string;
  color: string;
}

export function DeviceDetail({ device, onCommandSent }: DeviceDetailProps) {
  const [telemetryHistory, setTelemetryHistory] = useState<TelemetryData[]>([]);
  const [chartData, setChartData] = useState<ChartDataPoint[]>([]);
  const [currentDevice, setCurrentDevice] = useState<Device>(device);
  const [metricOrder, setMetricOrder] = useState<MetricInfo[]>([]);

  const { isConnected, subscribe, unsubscribe } = useSignalR(
    'http://localhost:5130/controlhub',
    { 'X-Api-Key': 'edgemonitor-dev-key-12345' }
  );

  // Subscribe to telemetry updates
  useEffect(() => {
    if (!isConnected) {
      console.log('[DeviceDetail] SignalR not connected yet, waiting...');
      return;
    }

    console.log('[DeviceDetail] Setting up SignalR subscriptions for device:', device.id);

    // Debug: Log ALL SignalR events
    if ((subscribe as any).__connection) {
      const conn = (subscribe as any).__connection;
      console.log('[DeviceDetail] Connection object:', conn);
    }

    const handleTelemetry = (...args: any[]) => {
      const [deviceId, data] = args as [string, TelemetryData];
      console.log('[DeviceDetail] Telemetry received:', deviceId, data);
      if (deviceId === device.id) {
        handleTelemetryUpdate(data);
      }
    };

    const handleDeviceConnected = (...args: any[]) => {
      const [deviceId] = args as [string];
      console.log('[DeviceDetail] Device connected:', deviceId);
      if (deviceId === device.id) {
        updateDeviceStatus('Online');
      }
    };

    const handleDeviceDisconnected = (...args: any[]) => {
      const [deviceId] = args as [string];
      console.log('[DeviceDetail] Device disconnected:', deviceId);
      if (deviceId === device.id) {
        updateDeviceStatus('Offline');
      }
    };

    subscribe('TelemetryReceived', handleTelemetry);
    subscribe('DeviceConnected', handleDeviceConnected);
    subscribe('DeviceDisconnected', handleDeviceDisconnected);

    return () => {
      console.log('[DeviceDetail] Cleaning up SignalR subscriptions');
      unsubscribe('TelemetryReceived');
      unsubscribe('DeviceConnected');
      unsubscribe('DeviceDisconnected');
    };
  }, [isConnected, device.id, subscribe, unsubscribe]);

  // Refresh device details
  useEffect(() => {
    const loadDevice = async () => {
      try {
        const updated = await deviceApi.getDevice(device.id);
        setCurrentDevice(updated);
      } catch (err) {
        console.error('Failed to load device details:', err);
      }
    };
    
    loadDevice();
    const interval = setInterval(loadDevice, 30000); // Refresh every 30s
    
    return () => clearInterval(interval);
  }, [device.id]);

  const handleTelemetryUpdate = (data: TelemetryData) => {
    const now = new Date();
    const timestampStr = now.toISOString();
    
    // Add to history (keep last 50 entries)
    setTelemetryHistory(prev => {
      const updated = [...prev, { ...data, timestamp: timestampStr }];
      return updated.slice(-50);
    });

    // Track metric order and assign colors
    setMetricOrder(prev => {
      if (!prev.find(m => m.name === data.metricName)) {
        const idx = prev.length;
        return [...prev, { 
          name: data.metricName, 
          color: `hsl(${idx * 60}, 70%, 50%)` 
        }];
      }
      return prev;
    });

    // Update chart data - use second-level granularity for grouping
    setChartData(prev => {
      const timestamp = now.toLocaleTimeString();
      
      // Find if we already have data for this second
      const existingIndex = prev.findIndex(p => p.timestamp === timestamp);
      
      if (existingIndex >= 0) {
        // Update existing timestamp with new metric
        const updated = [...prev];
        updated[existingIndex] = {
          ...updated[existingIndex],
          [data.metricName]: data.value
        };
        return updated;
      } else {
        // Create new data point
        const newPoint: ChartDataPoint = {
          timestamp,
          [data.metricName]: data.value
        };
        
        // Add new point and keep last 50 points for better visibility
        const updated = [...prev, newPoint];
        return updated.slice(-50);
      }
    });
  };

  const updateDeviceStatus = (status: string) => {
    setCurrentDevice(prev => ({ ...prev, status }));
  };

  const getStatusColor = (status: string) => {
    switch (status.toLowerCase()) {
      case 'online': return 'success';
      case 'offline': return 'error';
      case 'degraded': return 'warning';
      default: return 'default';
    }
  };

  const formatValue = (value: number, unit: string) => {
    return `${value.toFixed(2)} ${unit}`;
  };

  return (
    <Box>
      {/* Device Header */}
      <Card sx={{ mb: 2 }}>
        <CardContent>
          <Box display="flex" justifyContent="space-between" alignItems="start">
            <Box>
              <Typography variant="h5" component="h2" gutterBottom>
                {currentDevice.name}
              </Typography>
              <Typography variant="body2" color="text.secondary" gutterBottom>
                {currentDevice.type} • {currentDevice.protocol}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                ID: {currentDevice.id}
              </Typography>
            </Box>
            <Chip
              label={currentDevice.status}
              color={getStatusColor(currentDevice.status)}
              size="medium"
            />
          </Box>

          <Divider sx={{ my: 2 }} />

          <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr 1fr', sm: '1fr 1fr 1fr 1fr' }, gap: 2 }}>
            <Box>
              <Typography variant="caption" color="text.secondary">
                Location
              </Typography>
              <Typography variant="body2">{currentDevice.location}</Typography>
            </Box>
            <Box>
              <Typography variant="caption" color="text.secondary">
                Firmware
              </Typography>
              <Typography variant="body2">{currentDevice.firmware}</Typography>
            </Box>
            <Box>
              <Typography variant="caption" color="text.secondary">
                Last Seen
              </Typography>
              <Typography variant="body2">
                {new Date(currentDevice.lastSeenUtc).toLocaleString()}
              </Typography>
            </Box>
            <Box>
              <Typography variant="caption" color="text.secondary">
                Connection
              </Typography>
              <Chip
                label={isConnected ? 'Connected' : 'Disconnected'}
                color={isConnected ? 'success' : 'error'}
                size="small"
              />
            </Box>
          </Box>

          {currentDevice.capabilities && currentDevice.capabilities.length > 0 && (
            <>
              <Divider sx={{ my: 2 }} />
              <Typography variant="caption" color="text.secondary" gutterBottom>
                Capabilities
              </Typography>
              <Box display="flex" gap={1} flexWrap="wrap" mt={1}>
                {currentDevice.capabilities.map((cap, idx) => (
                  <Chip key={idx} label={cap} size="small" variant="outlined" />
                ))}
              </Box>
            </>
          )}
        </CardContent>
      </Card>

      {/* Real-time Telemetry Charts */}
      {chartData.length > 0 ? (
        <>
          {metricOrder.map((metric) => (
            <Card key={metric.name} sx={{ mb: 2 }}>
              <CardContent>
                <Typography variant="h6" gutterBottom>
                  {metric.name}
                </Typography>
                <ResponsiveContainer width="100%" height={200}>
                  <LineChart data={chartData}>
                    <CartesianGrid strokeDasharray="3 3" />
                    <XAxis 
                      dataKey="timestamp" 
                      tick={{ fontSize: 11 }}
                      interval="preserveStartEnd"
                    />
                    <YAxis />
                    <Tooltip />
                    <Line
                      type="monotone"
                      dataKey={metric.name}
                      stroke={metric.color}
                      strokeWidth={2}
                      dot={false}
                      connectNulls={true}
                    />
                  </LineChart>
                </ResponsiveContainer>
              </CardContent>
            </Card>
          ))}
        </>
      ) : (
        <Card sx={{ mb: 2 }}>
          <CardContent>
            <Typography variant="h6" gutterBottom>
              Real-time Telemetry
            </Typography>
            <Box display="flex" justifyContent="center" alignItems="center" height={200}>
              <Typography variant="body2" color="text.secondary">
                No telemetry data received yet. Waiting for updates...
              </Typography>
            </Box>
          </CardContent>
        </Card>
      )}

      {/* Recent Telemetry History */}
      <Card sx={{ mb: 2 }}>
        <CardContent>
          <Typography variant="h6" gutterBottom>
            Recent Telemetry
          </Typography>
          {telemetryHistory.length > 0 ? (
            <TableContainer component={Paper} sx={{ maxHeight: 400 }}>
              <Table stickyHeader size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>Timestamp</TableCell>
                    <TableCell>Metric</TableCell>
                    <TableCell align="right">Value</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {telemetryHistory.slice().reverse().map((entry, idx) => (
                    <TableRow key={idx}>
                      <TableCell>
                        {new Date(entry.timestamp).toLocaleTimeString()}
                      </TableCell>
                      <TableCell>{entry.metricName}</TableCell>
                      <TableCell align="right">
                        {formatValue(entry.value, entry.unit)}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableContainer>
          ) : (
            <Box display="flex" justifyContent="center" alignItems="center" minHeight={200}>
              <Typography variant="body2" color="text.secondary">
                No telemetry history available
              </Typography>
            </Box>
          )}
        </CardContent>
      </Card>

      {/* Command Form */}
      <CommandForm device={currentDevice} onCommandSent={onCommandSent} />
    </Box>
  );
}
