import { useState, useEffect } from 'react';
import {
  Card,
  CardContent,
  Typography,
  Chip,
  Box,
  CircularProgress,
  Alert
} from '@mui/material';
import type { Device } from '../services/api';
import { deviceApi } from '../services/api';
import { useSignalR } from '../hooks/useSignalR';

interface DeviceListProps {
  onDeviceSelect: (device: Device) => void;
}

export function DeviceList({ onDeviceSelect }: DeviceListProps) {
  const [devices, setDevices] = useState<Device[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const { isConnected, subscribe, unsubscribe } = useSignalR(
    'http://localhost:5130/controlhub',
    { 'X-Api-Key': 'edgemonitor-dev-key-12345' }
  );

  // Load devices
  useEffect(() => {
    loadDevices();
  }, []);

  // Subscribe to SignalR events
  useEffect(() => {
    if (isConnected) {
      subscribe('DeviceConnected', (...args: any[]) => {
        const [deviceId] = args as [string];
        console.log('Device connected:', deviceId);
        updateDeviceStatus(deviceId, 'Online');
      });

      subscribe('DeviceDisconnected', (...args: any[]) => {
        const [deviceId] = args as [string];
        console.log('Device disconnected:', deviceId);
        updateDeviceStatus(deviceId, 'Offline');
      });

      return () => {
        unsubscribe('DeviceConnected');
        unsubscribe('DeviceDisconnected');
      };
    }
  }, [isConnected, subscribe, unsubscribe]);

  const loadDevices = async () => {
    try {
      setLoading(true);
      const result = await deviceApi.getDevices({ top: 50 });
      setDevices(result.devices);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to load devices');
    } finally {
      setLoading(false);
    }
  };

  const updateDeviceStatus = (deviceId: string, status: string) => {
    setDevices(prev =>
      prev.map(d => d.id === deviceId ? { ...d, status, lastSeenUtc: new Date().toISOString() } : d)
    );
  };

  const getStatusColor = (status: string) => {
    switch (status.toLowerCase()) {
      case 'online': return 'success';
      case 'offline': return 'error';
      case 'degraded': return 'warning';
      default: return 'default';
    }
  };

  const getTypeIcon = (type: string) => {
    switch (type.toLowerCase()) {
      case 'display': return '🖥️';
      case 'codec': return '📹';
      case 'switcher': return '🔀';
      case 'sensor': return '📡';
      default: return '📱';
    }
  };

  if (loading) {
    return (
      <Box display="flex" justifyContent="center" alignItems="center" minHeight="200px">
        <CircularProgress />
      </Box>
    );
  }

  if (error) {
    return <Alert severity="error">{error}</Alert>;
  }

  return (
    <Box>
      <Box display="flex" justifyContent="space-between" alignItems="center" mb={2}>
        <Typography variant="h5" component="h2">
          Devices ({devices.length})
        </Typography>
        <Chip
          label={isConnected ? 'Connected' : 'Disconnected'}
          color={isConnected ? 'success' : 'error'}
          size="small"
        />
      </Box>

      <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 2 }}>
        {devices.map(device => (
          <Card
            key={device.id}
            sx={{
              cursor: 'pointer',
              '&:hover': {
                boxShadow: 6,
                transform: 'translateY(-2px)',
                transition: 'all 0.2s'
              }
            }}
            onClick={() => onDeviceSelect(device)}
          >
            <CardContent>
              <Box display="flex" justifyContent="space-between" alignItems="start" mb={1}>
                <Typography variant="h6" component="div" fontSize="1rem">
                  {getTypeIcon(device.type)} {device.name}
                </Typography>
                <Chip
                  label={device.status}
                  color={getStatusColor(device.status)}
                  size="small"
                />
              </Box>
              
              <Typography variant="body2" color="text.secondary" gutterBottom>
                {device.type} • {device.protocol}
              </Typography>
              
              <Typography variant="body2" color="text.secondary">
                {device.location}
              </Typography>

              <Typography variant="caption" color="text.secondary" display="block" mt={1}>
                Last seen: {new Date(device.lastSeenUtc).toLocaleString()}
              </Typography>
            </CardContent>
          </Card>
        ))}
      </Box>
    </Box>
  );
}
