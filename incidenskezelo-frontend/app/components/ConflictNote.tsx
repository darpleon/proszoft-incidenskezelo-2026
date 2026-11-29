import { Button, Popover } from "@mantine/core";
import { IconAlertTriangle } from "@tabler/icons-react";
import type { ReactNode } from "react";

export type ConflictAction = {
  label: string;
  onClick: () => void;
  primary?: boolean;
};

type ConflictNoteProps = {
  message: ReactNode;
  actions?: ConflictAction[];
};

export function ConflictNote({ message, actions = [] }: ConflictNoteProps) {
  return (
    <div role="alert" className="flex gap-2.5 text-[13px] leading-snug text-text-2">
      <IconAlertTriangle size={16} className="mt-px shrink-0 text-high" />
      <div className="min-w-0">
        <p className="m-0">{message}</p>
        {actions.length > 0 && (
          <div className="mt-2.5 flex flex-wrap gap-1.5">
            {actions.map((action) => (
              <Button
                key={action.label}
                size="xs"
                color="#0f717d"
                variant={action.primary ? "filled" : "default"}
                onClick={action.onClick}
              >
                {action.label}
              </Button>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}

type FieldConflictProps = ConflictNoteProps & {
  opened: boolean;
  children: ReactNode;
};

export function FieldConflict({ opened, message, actions, children }: FieldConflictProps) {
  return (
    <Popover opened={opened} position="bottom-start" width={270} shadow="md" closeOnClickOutside={false} closeOnEscape={false}>
      <Popover.Target>
        <div className={opened ? "-mx-1 rounded bg-high-bg px-1 ring-1 ring-high-line" : undefined}>{children}</div>
      </Popover.Target>
      <Popover.Dropdown className="border-high-line border-t-[3px] border-t-high">
        <ConflictNote message={message} actions={actions} />
      </Popover.Dropdown>
    </Popover>
  );
}
