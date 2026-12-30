import { useEffect } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import type { BootstrapResponse, RacePlanStateDto, TelemetryStatusDto } from "../api/contracts";
import { api } from "../api/client";
import { queryKeys } from "../api/queries";

/**
 * SignalR carries coalesced snapshots while connected. React Query polling remains the fallback
 * when the native transport is unavailable, so core screens do not depend on a live socket.
 */
export function LiveTelemetryBridge({
  bootstrap,
  connectInTests = false,
}: {
  bootstrap: BootstrapResponse;
  connectInTests?: boolean;
}) {
  const queryClient = useQueryClient();

  useEffect(() => {
    if (import.meta.env.MODE === "test" && !connectInTests) {
      return;
    }

    const connection = new HubConnectionBuilder()
      .withUrl("/hub/live", {
        accessTokenFactory: async () => (await api.liveTicket(bootstrap.csrfToken)).ticket,
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.None)
      .build();

    connection.on("telemetry", (status: TelemetryStatusDto) => {
      queryClient.setQueryData(queryKeys.telemetry, status);
    });
    connection.on("racePlan", (state: RacePlanStateDto) => {
      queryClient.setQueryData(queryKeys.racePlan, state);
    });
    void connection.start().catch(() => {
      // Polling keeps status fresh; a later reconnect obtains a new one-time ticket.
    });

    return () => {
      void connection.stop();
    };
  }, [bootstrap.csrfToken, connectInTests, queryClient]);

  return null;
}
