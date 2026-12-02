export interface IHealth {
  status: string;
  database: string;
  rabbitMq: string;
  simulator: string;
  lastEventReceivedAtUtc: string | null;
}
