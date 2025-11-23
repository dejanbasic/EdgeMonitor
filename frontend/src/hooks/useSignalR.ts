import { useEffect, useState, useCallback } from 'react';
import * as signalR from '@microsoft/signalr';

export interface UseSignalRResult {
  connection: signalR.HubConnection | null;
  isConnected: boolean;
  error: Error | null;
  subscribe: <T>(methodName: string, handler: (...args: T[]) => void) => void;
  unsubscribe: (methodName: string) => void;
  invoke: <TResult = void>(methodName: string, ...args: any[]) => Promise<TResult>;
}

export function useSignalR(hubUrl: string, headers?: Record<string, string>): UseSignalRResult {
  const [connection, setConnection] = useState<signalR.HubConnection | null>(null);
  const [isConnected, setIsConnected] = useState(false);
  const [error, setError] = useState<Error | null>(null);

  useEffect(() => {
    // Build URL with query parameters for headers (browser SignalR limitation)
    let finalUrl = hubUrl;
    if (headers) {
      const url = new URL(hubUrl);
      Object.entries(headers).forEach(([key, value]) => {
        url.searchParams.append(key, value);
      });
      finalUrl = url.toString();
    }

    const newConnection = new signalR.HubConnectionBuilder()
      .withUrl(finalUrl, {
        skipNegotiation: false
      })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (retryContext) => {
          if (retryContext.elapsedMilliseconds < 60000) {
            // Retry every 2-5 seconds for the first minute
            return 2000 + Math.random() * 3000;
          } else {
            // After 1 minute, retry every 10-20 seconds
            return 10000 + Math.random() * 10000;
          }
        }
      })
      .configureLogging(signalR.LogLevel.Information)
      .build();

    // Connection event handlers
    newConnection.onreconnecting((error) => {
      console.warn('SignalR reconnecting...', error);
      setIsConnected(false);
      setError(error || null);
    });

    newConnection.onreconnected((connectionId) => {
      console.log('SignalR reconnected:', connectionId);
      setIsConnected(true);
      setError(null);
    });

    newConnection.onclose((error) => {
      console.error('SignalR connection closed:', error);
      setIsConnected(false);
      setError(error || null);
    });

    // Start connection
    newConnection.start()
      .then(() => {
        console.log('SignalR Connected');
        console.log('[useSignalR] Connection methods:', Object.keys(newConnection));
        console.log('[useSignalR] Checking internal handlers...');
        
        // Expose connection for debugging
        (window as any).__signalrConnection = newConnection;
        
        setIsConnected(true);
        setConnection(newConnection);
        setError(null);
      })
      .catch(err => {
        console.error('SignalR Connection Error:', err);
        setError(err);
        setIsConnected(false);
      });

    // Cleanup
    return () => {
      if (newConnection.state === signalR.HubConnectionState.Connected) {
        newConnection.stop();
      }
    };
  }, [hubUrl]);

  const subscribe = useCallback(<T,>(methodName: string, handler: (...args: T[]) => void) => {
    if (connection) {
      console.log(`[useSignalR] Subscribing to '${methodName}', connection state:`, connection.state);
      
      // Directly subscribe without wrapping - the wrapping was breaking unsubscribe
      connection.on(methodName, (...args: any[]) => {
        console.log(`[useSignalR] Event '${methodName}' received:`, args);
        handler(...args as T[]);
      });
    } else {
      console.warn(`[useSignalR] Cannot subscribe to '${methodName}' - no connection`);
    }
  }, [connection]);

  const unsubscribe = useCallback((methodName: string) => {
    if (connection) {
      console.log(`[useSignalR] Unsubscribing from '${methodName}'`);
      connection.off(methodName);
    }
  }, [connection]);

  const invoke = useCallback(async <TResult = void,>(methodName: string, ...args: any[]): Promise<TResult> => {
    if (!connection) {
      throw new Error('SignalR connection not established');
    }
    return await connection.invoke<TResult>(methodName, ...args);
  }, [connection]);

  return { connection, isConnected, error, subscribe, unsubscribe, invoke };
}
