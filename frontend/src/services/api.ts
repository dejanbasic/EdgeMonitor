import axios from 'axios';

const API_BASE_URL = 'http://localhost:5130/api';
const API_KEY = 'edgemonitor-dev-key-12345';

const api = axios.create({
  baseURL: API_BASE_URL,
  headers: {
    'X-Api-Key': API_KEY,
    'Content-Type': 'application/json'
  }
});

export interface Device {
  id: string;
  name: string;
  type: string;
  protocol: string;
  capabilities: string[];
  status: string;
  location: string;
  firmware: string;
  lastSeenUtc: string;
  etag: string;
}

export interface DeviceListResult {
  devices: Device[];
  totalCount: number;
  continuationToken: string | null;
}

export interface CommandResult {
  commandId: string;
  deviceId: string;
  commandName: string;
  status: string;
  result?: string;
  errorMessage?: string;
  createdAtUtc: string;
  completedAtUtc?: string;
  correlationId: string;
  retryCount: number;
}

export const deviceApi = {
  getDevices: async (params?: {
    top?: number;
    after?: string;
    status?: string;
    type?: string;
    search?: string;
  }): Promise<DeviceListResult> => {
    const response = await api.get<DeviceListResult>('/devices', { params });
    return response.data;
  },

  getDevice: async (id: string): Promise<Device> => {
    const response = await api.get<Device>(`/devices/${id}`);
    return response.data;
  },

  updateDevice: async (id: string, updates: {
    location?: string;
    firmware?: string;
    status?: string;
  }, etag: string): Promise<Device> => {
    const response = await api.put<Device>(`/devices/${id}`, updates, {
      headers: { 'If-Match': etag }
    });
    return response.data;
  },

  sendCommand: async (deviceId: string, command: {
    command: string;
    parameters?: string;
    idempotencyKey?: string;
  }): Promise<CommandResult> => {
    const response = await api.post<CommandResult>(`/devices/${deviceId}/commands`, command);
    return response.data;
  },

  getCommand: async (deviceId: string, commandId: string): Promise<CommandResult> => {
    const response = await api.get<CommandResult>(`/devices/${deviceId}/commands/${commandId}`);
    return response.data;
  }
};

export const healthApi = {
  getHealth: async () => {
    const response = await api.get('/health', {
      baseURL: 'http://localhost:5130'
    });
    return response.data;
  },

  getMetrics: async () => {
    const response = await api.get('/metrics', {
      baseURL: 'http://localhost:5130'
    });
    return response.data;
  }
};
