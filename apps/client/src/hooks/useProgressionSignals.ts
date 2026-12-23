import { useEffect } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { toAbsoluteUrl } from '@duovita/api-client';
import { useQueryClient } from '@tanstack/react-query';
import { queryKeys } from '../api/queries';

/**
 * Feature #53: listens for the invalidation-only `progressionChanged` and
 * `progressionReminderDelivered` SignalR events (the payload carries no progression or reminder
 * content — constitution §III) and refetches the authorized progress and reminder reads.
 * Modeled on useChapterMessageSignals: a dedicated connection so the shared world hub helper
 * stays untouched, and a failed connection degrades to explicit refresh.
 */
export function useProgressionSignals(): void {
	const queryClient = useQueryClient();

	useEffect(() => {
		// SignalR requires an absolute URL; the contract base stays relative on the web, so
		// resolve against the page origin (native shells set an absolute base instead).
		const hubUrl = toAbsoluteUrl('/hubs/worlds');
		const absoluteHubUrl = /^https?:\/\//i.test(hubUrl) ? hubUrl : `${window.location.origin}${hubUrl}`;
		const connection = new HubConnectionBuilder()
			.withUrl(absoluteHubUrl, { withCredentials: true })
			.withAutomaticReconnect([0, 2000, 5000, 10000])
			.configureLogging(LogLevel.Warning)
			.build();

		const invalidate = (): void => {
			void queryClient.refetchQueries({ queryKey: queryKeys.progress });
			void queryClient.refetchQueries({ queryKey: queryKeys.reminders });
		};
		connection.on('progressionChanged', invalidate);
		connection.on('progressionReminderDelivered', invalidate);

		const connect = (): void => {
			if (connection.state !== HubConnectionState.Disconnected) return;
			connection.start().catch(() => {
				// Live signals are optional; the UI still works through explicit refresh.
			});
		};
		connect();
		connection.onreconnected(invalidate);

		return () => {
			connection.off('progressionChanged', invalidate);
			connection.off('progressionReminderDelivered', invalidate);
			connection.off('reconnected', invalidate);
			void connection.stop().catch(() => undefined);
		};
	}, [queryClient]);
}
