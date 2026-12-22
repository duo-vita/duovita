import { useEffect, useState } from 'react';
import { useChapter } from '../api/queries';
import type { ChapterConnectionState } from '../components/chapter/types';
import { useChapterLiveUpdates } from './useWorldLiveUpdates';

/** Authoritative chapter query plus the network/live connection state used by the shell. */
export function useChapterState(chapterId: string) {
	const chapter = useChapter(chapterId);
	const liveStatus = useChapterLiveUpdates(chapterId, chapter.data?.version ?? 0);
	const [online, setOnline] = useState(() => typeof navigator === 'undefined' || navigator.onLine);

	useEffect(() => {
		const onOnline = () => setOnline(true);
		const onOffline = () => setOnline(false);
		window.addEventListener('online', onOnline);
		window.addEventListener('offline', onOffline);
		return () => {
			window.removeEventListener('online', onOnline);
			window.removeEventListener('offline', onOffline);
		};
	}, []);

	const connection: ChapterConnectionState = !online || liveStatus === 'disconnected'
		? 'offline'
		: liveStatus === 'connecting' || liveStatus === 'reconnecting'
			? 'reconnecting'
			: 'connected';

	return { chapter, connection, online, liveStatus };
}
