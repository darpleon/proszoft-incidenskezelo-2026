import { HoverCard } from "@mantine/core";
import { useEffect, useState } from "react";
import api from "~/api/api";
import type { IHealth } from "~/interfaces/IHealth";
import { formatAge } from "~/lib/format";

type PartStatus = "checking" | "ok" | "down";

type SystemPart = {
  name: string;
  status: PartStatus;
  detail: string;
};

const refreshIntervalMs = 30_000;

const dotColor: Record<PartStatus, string> = {
  checking: "bg-nav-dim",
  ok: "bg-ok",
  down: "bg-crit",
};

function lastEventText(health: IHealth): string {
  return health.lastEventReceivedAtUtc ? `last event ${formatAge(health.lastEventReceivedAtUtc)}` : "no events yet";
}

function toParts(health: IHealth | null, failed: boolean): SystemPart[] {
  if (failed) {
    return [
      { name: "Backend", status: "down", detail: "Not reachable" },
      { name: "RabbitMQ", status: "down", detail: "Unknown" },
      { name: "Simulator", status: "down", detail: "Unknown" },
    ];
  }

  if (!health) {
    return ["Backend", "RabbitMQ", "Simulator"].map((name) => ({ name, status: "checking", detail: "Checking..." }));
  }

  const databaseOk = health.database === "ok";
  const rabbitMqOk = health.rabbitMq === "ok";
  const simulatorOk = health.simulator === "ok";

  return [
    { name: "Backend", status: databaseOk ? "ok" : "down", detail: databaseOk ? "Database connected" : "Database unavailable" },
    { name: "RabbitMQ", status: rabbitMqOk ? "ok" : "down", detail: rabbitMqOk ? "Consumer connected" : "Not connected, retrying" },
    {
      name: "Simulator",
      status: simulatorOk ? "ok" : "down",
      detail: simulatorOk ? `Reachable, ${lastEventText(health)}` : "Not reachable",
    },
  ];
}

function summary(parts: SystemPart[]): { status: PartStatus; label: string } {
  if (parts.some((part) => part.status === "checking")) return { status: "checking", label: "Connecting..." };

  const problems = parts.filter((part) => part.status === "down").length;
  if (problems === 0) return { status: "ok", label: "All systems connected" };
  return { status: "down", label: problems === 1 ? "1 problem" : `${problems} problems` };
}

export function SystemStatus() {
  const [health, setHealth] = useState<IHealth | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    const check = () =>
      api.Health.getHealth()
        .then((response) => {
          setHealth(response.data);
          setFailed(false);
        })
        .catch(() => setFailed(true));

    check();
    const timer = window.setInterval(check, refreshIntervalMs);
    return () => window.clearInterval(timer);
  }, []);

  const parts = toParts(health, failed);
  const overall = summary(parts);

  return (
    <HoverCard position="bottom-end" width={260} shadow="md" openDelay={100}>
      <HoverCard.Target>
        <div className="flex cursor-default items-center gap-2 text-xs whitespace-nowrap text-nav-dim">
          <i className={`size-1.5 rounded-full ${dotColor[overall.status]}`} />
          <span className={overall.status === "down" ? "text-nav-crit" : ""}>{overall.label}</span>
        </div>
      </HoverCard.Target>
      <HoverCard.Dropdown p={6}>
        {parts.map((part) => (
          <div key={part.name} className="flex items-start gap-2.5 border-line p-2 not-first:border-t">
            <i className={`mt-1.5 size-1.5 shrink-0 rounded-full ${dotColor[part.status]}`} />
            <div>
              <div className="text-sm font-semibold text-text">{part.name}</div>
              <div className="text-xs text-text-2">{part.detail}</div>
            </div>
          </div>
        ))}
      </HoverCard.Dropdown>
    </HoverCard>
  );
}
