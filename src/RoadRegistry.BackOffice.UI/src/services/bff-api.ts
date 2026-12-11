import { trimEnd } from "lodash";
import { AxiosHttpApiClient } from "./api-client";
import RoadRegistry from "@/types/road-registry";
import { BFF_ENDPOINT } from "@/environment";

const endpoint = trimEnd(BFF_ENDPOINT, "/");

// The BFF (backend for frontend) does the login at ACM/IDM and keeps the tokens of the user. The portal only has a
// session cookie, which script cannot read and which the browser sends along by itself. Calls for the API go to the
// BFF, which adds the token and sends them on.
export const BffApi = {
  endpoint,
  // Not a call but a page the browser goes to: the BFF answers with a redirect to ACM/IDM, and sends the browser back
  // to `returnTo` in the portal when the login is done.
  getLoginUrl(returnTo: string): string {
    return `${endpoint}/api/auth/login?returnTo=${encodeURIComponent(returnTo || "/")}`;
  },
  getAuthenticatedUser: async (): Promise<RoadRegistry.UserInfo> => {
    // A 401 here is simply "not logged in", not a reason to send the user anywhere.
    const apiClient = new AxiosHttpApiClient({ noRedirectOnUnauthorized: true });
    const response = await apiClient.get<RoadRegistry.UserInfo>(`${endpoint}/api/me`);
    return response.data;
  },
  // Ends the session at the BFF. The answer says where to send the browser to end the session at ACM/IDM as well.
  logout: async (): Promise<string | null> => {
    const apiClient = new AxiosHttpApiClient({ noRedirectOnUnauthorized: true });
    const response = await apiClient.post<{ logoutUrl: string | null }>(`${endpoint}/api/auth/logout`);
    return response.data?.logoutUrl ?? null;
  },
};
export default BffApi;
