import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  getApiAdminReports,
  getApiAdminReportsReportIdEvidence,
  getApiAdminWorlds,
  getApiAuthMe,
  getApiCatalog,
  postApiAdminReportsReportIdResolve,
  postApiAuthLogin,
  postApiAuthLogout,
  unwrapData
} from '@duovita/api-client';
import type {
  AdminChapterReportView,
  AdminReportEvidenceView,
  AdminWorldView,
  CatalogResponse,
  SessionInfo
} from '@duovita/api-client';

export const adminQueryKeys = {
  session: ['admin', 'session'] as const,
  worlds: ['admin', 'worlds'] as const,
  catalog: ['admin', 'catalog'] as const,
  reports: (status: string) => ['admin', 'reports', status || 'all'] as const,
  reportEvidence: (reportId: string) => ['admin', 'reports', 'evidence', reportId] as const
};

export function useSession() {
  return useQuery({
	queryKey: adminQueryKeys.session,
	queryFn: async ({ signal }) => unwrapData<SessionInfo>(await getApiAuthMe({ signal })),
	staleTime: 60_000
  });
}

export function useAdminWorlds() {
  return useQuery({
	queryKey: adminQueryKeys.worlds,
	queryFn: async ({ signal }) => unwrapData<AdminWorldView[]>(await getApiAdminWorlds({ signal }))
  });
}

/** Catalog names for localized purchase lines; failures degrade to the raw item id. */
export function useCatalog() {
  return useQuery({
	queryKey: adminQueryKeys.catalog,
	queryFn: async ({ signal }) => unwrapData<CatalogResponse>(await getApiCatalog({ signal })),
	staleTime: 5 * 60_000
  });
}

export function useLogin() {
  const queryClient = useQueryClient();
  return useMutation({
	mutationFn: async (userName: string) => {
	  await postApiAuthLogin({ userName });
	  await queryClient.invalidateQueries({ queryKey: adminQueryKeys.session });
	}
  });
}

export function useLogout() {
	const queryClient = useQueryClient();
	return useMutation({
	mutationFn: async () => {
		await postApiAuthLogout();
	},
	onSettled: () => queryClient.clear()
	});
}

/**
 * Feature #110 moderation surface. `status` is one of '' (all), 'submitted', 'resolved';
 * the raw filter value goes to the contract `status` query parameter.
 */
export function useAdminReports(status: string) {
	return useQuery({
	queryKey: adminQueryKeys.reports(status),
	queryFn: async ({ signal }) =>
		unwrapData<AdminChapterReportView[]>(
		await getApiAdminReports(status ? { status } : undefined, { signal })
		)
	});
}

/** Evidence for one report; enabled only while the operator has the report expanded. */
export function useAdminReportEvidence(reportId: string | null) {
	return useQuery({
	queryKey: adminQueryKeys.reportEvidence(reportId ?? ''),
	queryFn: async ({ signal }) =>
		unwrapData<AdminReportEvidenceView>(
		await getApiAdminReportsReportIdEvidence(reportId ?? '', { signal })
		),
	enabled: reportId !== null && reportId.length > 0,
	retry: false
	});
}

/** Resolves one report with a decision note and refreshes the report list and its evidence. */
export function useResolveAdminReport(reportId: string) {
	const queryClient = useQueryClient();
	return useMutation({
	mutationKey: ['admin', 'reports', 'resolve', reportId] as const,
	mutationFn: async (decisionNote: string): Promise<AdminChapterReportView> =>
		unwrapData<AdminChapterReportView>(
		await postApiAdminReportsReportIdResolve(reportId, { decisionNote })
		),
	onSuccess: () =>
		Promise.all([
		queryClient.invalidateQueries({ queryKey: ['admin', 'reports'] }),
		queryClient.invalidateQueries({ queryKey: adminQueryKeys.reportEvidence(reportId) })
		])
	});
}
