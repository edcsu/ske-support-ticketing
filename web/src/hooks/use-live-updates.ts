"use client";

import { useEffect } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { requestedBy } from "@/lib/api";
import { keys } from "@/lib/queries";

/**
 * Listens for changes over SignalR and refreshes what's on screen.
 * The messages only say that something changed. The data still comes from the normal, checked calls.
 */
export function useLiveUpdates() {
  const client = useQueryClient();

  useEffect(() => {
    const connection = new HubConnectionBuilder()
      .withUrl("/api/live", { headers: requestedBy })
      .withAutomaticReconnect([0, 2000, 10_000, 30_000, 60_000])
      .configureLogging(LogLevel.Error)
      .build();

    // A bulk change sends many messages at once, so wait a moment and refresh the lists once.
    let waiting: ReturnType<typeof setTimeout> | undefined;
    const refreshLists = () => {
      clearTimeout(waiting);
      waiting = setTimeout(() => {
        client.invalidateQueries({ queryKey: keys.tickets });
        client.invalidateQueries({ queryKey: keys.dashboard });
        client.invalidateQueries({ queryKey: keys.portal });
      }, 400);
    };

    connection.on("ticketChanged", (id: string) => {
      refreshLists();
      client.invalidateQueries({ queryKey: keys.documents(id) });
      client.invalidateQueries({ queryKey: keys.rating(id) });
    });
    connection.on("alertsAdded", () => client.invalidateQueries({ queryKey: keys.alerts }));
    // We may have missed something while the line was down.
    connection.onreconnected(() => client.invalidateQueries());

    // If it can't connect, the lists still refresh every minute on their own.
    const started = connection.start().catch(() => {});
    return () => {
      clearTimeout(waiting);
      started.then(() => connection.stop());
    };
  }, [client]);
}
