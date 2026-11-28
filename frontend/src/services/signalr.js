import * as signalR from '@microsoft/signalr';

const HUB_BASE = import.meta.env.VITE_API_BASE_URL || '';

export function createRatesHubConnection() {
  return new signalR.HubConnectionBuilder()
    .withUrl(`${HUB_BASE}/hubs/rates`)
    .withAutomaticReconnect([0, 1500, 3000, 5000, 10000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();
}
