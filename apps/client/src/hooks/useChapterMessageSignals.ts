import { useEffect } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { toAbsoluteUrl } from '@duovita/api-client';
import { useQueryClient } from '@tanstack/react-query';
import { queryKeys } from '../api/queries';

/**
 * Feature #52 (T015): listens for the invalidation-only `chapterMessagePosted` SignalR event
 * (the payload carries no message content — constitution §III) and refetches the authorized
 * message history. The shared world hub helper only registers the four 002 event names, so this
 * dedicated connection registers the 003 event without touching the contract package. A failed
 * connection degrades to explicit refresh, exactly like the other live updates.
 */
export function useChapterMessageSignals(chapterId: string | undefined): void {
	const queryClient = useQueryClient();

	useEffect(() => {
		if (!chapterId) return;

		// SignalR requires an absolute URL; the contract base stays relative on the web, so
		// resolve against the page origin (native shells set an absolute base instead).
		const hubUrl = toAbsoluteUrl('/hubs/worlds');
		const absoluteHubUrl = /^https?:\/\//i.test(hubUrl) ? hubUrl : `${window.location.origin}${hubUrl}`;
		const connection = new HubConnectionBuilder()
			.withUrl(absoluteHubUrl, { withCredentials: true })
			.withAutomaticReconnect([0, 2000, 5000, 10000])
			.configureLogging(LogLevel.Warning)
			.build();

		const onMessagePosted = (): void => {
			void queryClient.invalidateQueries({ queryKey: queryKeys.chapterMessages(chapterId) });
			// The send also bumps nothing else, but a posted message can coincide with a partner
			// action; the authorized chapter refetch keeps both views reconciled.
			void queryClient.invalidateQueries({ queryKey: queryKeys.chapter(chapterId) });
		};
		connection.on('chapterMessagePosted', onMessagePosted);

		const connect = (): void => {
			if (connection.state !== HubConnectionState.Disconnected) return;
			connection.start().catch(() => {
				// Live signals are optional; the UI still works through explicit refresh.
			});
		};
		connect();
		const reconnected = (): void => {
			void queryClient.invalidateQueries({ queryKey: queryKeys.chapterMessages(chapterId) });
		};
		connection.onreconnected(reconnected);

		return () => {
			connection.off('chapterMessagePosted', onMessagePosted);
			connection.off('reconnected', reconnected);
			void connection.stop().catch(() => undefined);
		};
	}, [chapterId, queryClient]);
}
