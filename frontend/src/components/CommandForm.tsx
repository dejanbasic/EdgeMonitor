import { useState, useEffect } from 'react';
import {
  Card,
  CardContent,
  Typography,
  TextField,
  Button,
  Box,
  MenuItem,
  Alert,
  Snackbar,
  CircularProgress
} from '@mui/material';
import { Send } from '@mui/icons-material';
import type { Device } from '../services/api';
import { deviceApi } from '../services/api';
import { useSignalR } from '../hooks/useSignalR';

interface CommandFormProps {
  device: Device;
  onCommandSent?: () => void;
}

const COMMON_COMMANDS = [
  { name: 'Restart', description: 'Restart the device', params: '{}' },
  { name: 'UpdateFirmware', description: 'Update device firmware', params: '{"url": "https://firmware.example.com/latest.bin"}' },
  { name: 'SetBrightness', description: 'Set display brightness', params: '{"level": 75}' },
  { name: 'SetVolume', description: 'Set audio volume', params: '{"level": 50}' },
  { name: 'GetStatus', description: 'Get device status', params: '{}' },
  { name: 'Custom', description: 'Custom command', params: '{}' }
];

export function CommandForm({ device, onCommandSent }: CommandFormProps) {
  const [commandName, setCommandName] = useState('');
  const [parameters, setParameters] = useState('{}');
  const [idempotencyKey, setIdempotencyKey] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [commandResult, setCommandResult] = useState<string | null>(null);

  const { isConnected, subscribe, unsubscribe } = useSignalR(
    'http://localhost:5130/controlhub',
    { 'X-Api-Key': 'edgemonitor-dev-key-12345' }
  );

  useEffect(() => {
    // Generate a new idempotency key on mount
    generateIdempotencyKey();
  }, []);

  useEffect(() => {
    if (isConnected) {
      subscribe('CommandCompleted', (...args: any[]) => {
        const [commandId, result] = args as [string, { success: boolean; message?: string; data?: any }];
        console.log('Command completed:', commandId, result);
        
        if (result.success) {
          setCommandResult(`Command completed successfully: ${result.message || 'OK'}`);
        } else {
          setCommandResult(`Command failed: ${result.message || 'Unknown error'}`);
        }
      });

      return () => {
        unsubscribe('CommandCompleted');
      };
    }
  }, [isConnected, subscribe, unsubscribe]);

  const generateIdempotencyKey = () => {
    const uuid = crypto.randomUUID();
    setIdempotencyKey(uuid);
  };

  const handleCommandChange = (cmd: string) => {
    setCommandName(cmd);
    const command = COMMON_COMMANDS.find(c => c.name === cmd);
    if (command) {
      setParameters(command.params);
    }
  };

  const validateJson = (json: string): boolean => {
    try {
      JSON.parse(json);
      return true;
    } catch {
      return false;
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    
    // Validation
    if (!commandName || commandName.trim() === '') {
      setError('Command name is required');
      return;
    }

    if (parameters && !validateJson(parameters)) {
      setError('Parameters must be valid JSON');
      return;
    }

    if (device.status.toLowerCase() !== 'online') {
      setError('Cannot send commands to offline devices');
      return;
    }

    setLoading(true);
    setError(null);
    setCommandResult(null);

    try {
      const result = await deviceApi.sendCommand(device.id, {
        command: commandName,
        parameters: parameters || undefined,
        idempotencyKey: idempotencyKey
      });

      setSuccessMessage(`Command sent successfully! ID: ${result.commandId}`);
      
      // Reset form
      setCommandName('');
      setParameters('{}');
      generateIdempotencyKey();
      
      // Notify parent
      if (onCommandSent) {
        onCommandSent();
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to send command');
    } finally {
      setLoading(false);
    }
  };

  const handleCloseSnackbar = () => {
    setSuccessMessage(null);
  };

  return (
    <Card>
      <CardContent>
        <Typography variant="h6" gutterBottom>
          Send Command
        </Typography>

        {device.status.toLowerCase() !== 'online' && (
          <Alert severity="warning" sx={{ mb: 2 }}>
            Device is {device.status.toLowerCase()}. Commands can only be sent to online devices.
          </Alert>
        )}

        <Box component="form" onSubmit={handleSubmit}>
          <TextField
            select
            fullWidth
            label="Command"
            value={commandName}
            onChange={(e) => handleCommandChange(e.target.value)}
            disabled={loading || device.status.toLowerCase() !== 'online'}
            margin="normal"
            required
          >
            {COMMON_COMMANDS.map((cmd) => (
              <MenuItem key={cmd.name} value={cmd.name}>
                {cmd.name} - {cmd.description}
              </MenuItem>
            ))}
          </TextField>

          <TextField
            fullWidth
            label="Parameters (JSON)"
            value={parameters}
            onChange={(e) => setParameters(e.target.value)}
            disabled={loading}
            margin="normal"
            multiline
            rows={4}
            helperText="Enter command parameters as JSON object"
          />

          <TextField
            fullWidth
            label="Idempotency Key"
            value={idempotencyKey}
            onChange={(e) => setIdempotencyKey(e.target.value)}
            disabled={loading}
            margin="normal"
            helperText="Unique key to prevent duplicate command execution"
            InputProps={{
              endAdornment: (
                <Button
                  size="small"
                  onClick={generateIdempotencyKey}
                  disabled={loading}
                >
                  Generate
                </Button>
              )
            }}
          />

          {error && (
            <Alert severity="error" sx={{ mt: 2 }}>
              {error}
            </Alert>
          )}

          {commandResult && (
            <Alert 
              severity={commandResult.includes('successfully') ? 'success' : 'error'} 
              sx={{ mt: 2 }}
            >
              {commandResult}
            </Alert>
          )}

          <Box display="flex" gap={2} mt={3}>
            <Button
              type="submit"
              variant="contained"
              disabled={loading || device.status.toLowerCase() !== 'online'}
              startIcon={loading ? <CircularProgress size={20} /> : <Send />}
              fullWidth
            >
              {loading ? 'Sending...' : 'Send Command'}
            </Button>

            <Button
              variant="outlined"
              onClick={() => {
                setCommandName('');
                setParameters('{}');
                generateIdempotencyKey();
                setError(null);
                setCommandResult(null);
              }}
              disabled={loading}
            >
              Reset
            </Button>
          </Box>
        </Box>

        <Snackbar
          open={!!successMessage}
          autoHideDuration={6000}
          onClose={handleCloseSnackbar}
          anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
        >
          <Alert onClose={handleCloseSnackbar} severity="success" sx={{ width: '100%' }}>
            {successMessage}
          </Alert>
        </Snackbar>
      </CardContent>
    </Card>
  );
}
