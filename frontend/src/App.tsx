import { useState } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ThemeProvider, createTheme } from '@mui/material/styles';
import { CssBaseline, Box, Container, Typography, Paper } from '@mui/material';
import { DeviceList } from './components/DeviceList';
import { DeviceDetail } from './components/DeviceDetail';
import type { Device } from './services/api';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 5 * 60 * 1000, // 5 minutes
      gcTime: 10 * 60 * 1000, // 10 minutes
      retry: 3,
      refetchOnWindowFocus: true
    }
  }
});

const theme = createTheme({
  palette: {
    mode: 'light',
    primary: {
      main: '#1976d2'
    },
    secondary: {
      main: '#dc004e'
    }
  },
  typography: {
    fontFamily: '"Roboto", "Helvetica", "Arial", sans-serif'
  },
  components: {
    MuiCard: {
      styleOverrides: {
        root: {
          borderRadius: 8
        }
      }
    }
  }
});

function App() {
  const [selectedDevice, setSelectedDevice] = useState<Device | null>(null);

  return (
    <QueryClientProvider client={queryClient}>
      <ThemeProvider theme={theme}>
        <CssBaseline />
        <Box sx={{ minHeight: '100vh', bgcolor: '#f5f5f5', py: 3 }}>
          <Container maxWidth="xl">
            {/* Header */}
            <Paper sx={{ mb: 3, p: 2 }}>
              <Typography variant="h4" component="h1" gutterBottom>
                EdgeMonitor - Device Management & Monitoring
              </Typography>
              <Typography variant="body2" color="text.secondary">
                Real-time device monitoring and command execution platform
              </Typography>
            </Paper>

            {/* Main Content */}
            <Box display="flex" gap={3} flexDirection={{ xs: 'column', lg: 'row' }}>
              {/* Device List - Left Side */}
              <Box flex={{ xs: '1', lg: '0 0 400px' }}>
                <DeviceList onDeviceSelect={setSelectedDevice} />
              </Box>

              {/* Device Detail - Right Side */}
              <Box flex="1">
                {selectedDevice ? (
                  <DeviceDetail
                    key={selectedDevice.id}
                    device={selectedDevice}
                    onCommandSent={() => {
                      console.log('Command sent to device:', selectedDevice.name);
                    }}
                  />
                ) : (
                  <Paper sx={{ p: 4, textAlign: 'center', minHeight: 400 }}>
                    <Typography variant="h6" color="text.secondary" gutterBottom>
                      No Device Selected
                    </Typography>
                    <Typography variant="body2" color="text.secondary">
                      Select a device from the list to view details and send commands
                    </Typography>
                  </Paper>
                )}
              </Box>
            </Box>
          </Container>
        </Box>
      </ThemeProvider>
    </QueryClientProvider>
  );
}

export default App;
