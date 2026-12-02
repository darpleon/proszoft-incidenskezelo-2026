import { HoverCard } from "@mantine/core";
import type { IAffectedService } from "~/interfaces/IIncident";

type AffectedServicesProps = {
  services: IAffectedService[];
};

export function AffectedServices({ services }: AffectedServicesProps) {
  if (services.length === 0) {
    return <span className="font-medium text-text-3">No linked events</span>;
  }

  const [first, ...rest] = services;

  return (
    <>
      <span>{first.name}</span>
      {rest.length > 0 && (
        <HoverCard position="bottom-start" shadow="md" openDelay={100} closeDelay={150}>
          <HoverCard.Target>
            <button
              type="button"
              aria-label={`Show all ${services.length} services`}
              className="inline-flex h-5 items-center rounded-full border border-line bg-panel-2 px-[7px] text-[11.5px] font-medium text-text-2 hover:border-petrol-line hover:bg-petrol-bg hover:text-petrol"
            >
              +{rest.length}
            </button>
          </HoverCard.Target>
          <HoverCard.Dropdown className="min-w-[230px] px-0 py-1.5">
            <span className="block px-3 pt-1 pb-1.5 text-[11.5px] text-text-3">
              {services.length} services from linked events
            </span>
            {services.map((service) => (
              <div key={service.code} className="flex items-baseline gap-3 px-3 py-[5px] text-[13px]">
                <span className="font-medium">{service.name}</span>
                <code className="ml-auto font-mono text-[11.5px] text-text-2">{service.code}</code>
              </div>
            ))}
          </HoverCard.Dropdown>
        </HoverCard>
      )}
    </>
  );
}
