import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  getApiAdminWorlds,
  getApiAuthMe,
  getApiCatalog,
  postApiAuthLogin,
  postApiAuthLogout,
  unwrapData
} from '@duovita/api-client';
import type { AdminWorldView, CatalogResponse, SessionInfo } from '@duovita/api-client';

export const adminQueryKeys = {
  session: ['admin', 'session'] as const,
  worlds: ['admin', 'worlds'] as const,
  catalog: ['admin', 'catalog'] as const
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
