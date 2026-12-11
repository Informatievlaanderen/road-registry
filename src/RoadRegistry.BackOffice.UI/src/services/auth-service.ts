import { reactive } from "vue";
import router from "@/router";

import PublicApi from "./public-api";
import BffApi from "./bff-api";
import UserTokenResult from "@/auth/userTokenResult";
import OidcClient from "@/auth/roadRegistryOidcClient";
import RoadRegistry from "@/types/road-registry";
import { featureToggles } from "@/environment";

const WR_AUTH_APIKEY = "RoadRegistry.BackOffice.UI.Authentication.ApiKey";
const WR_AUTH_OIDC_VERIFIER = "RoadRegistry.BackOffice.UI.Authentication.OidcVerifier";
const WR_AUTH_ID_TOKEN = "RoadRegistry.BackOffice.UI.Authentication.IdToken";
const WR_AUTH_ACCESS_TOKEN = "RoadRegistry.BackOffice.UI.Authentication.AccessToken";
const WR_AUTH_REDIRECT_URL = "RoadRegistry.BackOffice.UI.Authentication.RedirectUrl";

export const isAuthenticated = reactive({
  state: false,
});

export const user = reactive({
  state: UserTokenResult.empty(),
});

export const AuthService = {
  reset() {
    sessionStorage.removeItem(WR_AUTH_APIKEY);
    sessionStorage.removeItem(WR_AUTH_OIDC_VERIFIER);
    sessionStorage.removeItem(WR_AUTH_ID_TOKEN);
    sessionStorage.removeItem(WR_AUTH_ACCESS_TOKEN);
    sessionStorage.removeItem(WR_AUTH_REDIRECT_URL);

    isAuthenticated.state = false;
    user.state = UserTokenResult.empty();
  },
  getApiKey(): string | null {
    // With the BFF there is no logging in with an API key: every call goes through the BFF, on a session.
    if (featureToggles.useBff) {
      return null;
    }
    return sessionStorage.getItem(WR_AUTH_APIKEY);
  },
  getAccessToken(): string | null {
    return sessionStorage.getItem(WR_AUTH_ACCESS_TOKEN);
  },
  async initialize(): Promise<void> {
    // With the BFF the portal does not talk to ACM/IDM itself, so it does not need to know where ACM/IDM is.
    if (!featureToggles.useBff) {
      await OidcClient.initialize();
    }
    await this.checkAuthentication();
  },
  async loginApiKey(key: string, url: string): Promise<boolean> {
    if (featureToggles.useBff) {
      return false;
    }

    sessionStorage.setItem(WR_AUTH_APIKEY, key);
    const isAuthenticated = await this.checkAuthentication();
    if (isAuthenticated) {
      router.push(url || "/");
      return true;
    }

    sessionStorage.removeItem(WR_AUTH_APIKEY);
    return false;
  },
  async loginAcmIdm(url: string): Promise<void> {
    if (featureToggles.useBff) {
      // The BFF takes it from here and sends the browser back to `url` once logged in. Nothing is kept in the
      // browser: no verifier, no tokens, not even where to go next.
      window.location.href = BffApi.getLoginUrl(url);
      return;
    }

    await OidcClient.initialize();

    const request = await OidcClient.instance.createSigninRequest({});

    sessionStorage.setItem(WR_AUTH_OIDC_VERIFIER, request.state.code_verifier as string);
    sessionStorage.setItem(WR_AUTH_REDIRECT_URL, url);
    window.location.href = request.url;
  },
  async completeAcmIdmLogin(code: string): Promise<void> {
    const verifier = sessionStorage.getItem(WR_AUTH_OIDC_VERIFIER) as string;
    const redirectUri = OidcClient.instance.settings.redirect_uri;
    const exchangeResponse = await PublicApi.Security.getExchangeCode(code, verifier, redirectUri);
    sessionStorage.setItem(WR_AUTH_ID_TOKEN, exchangeResponse.idToken);
    sessionStorage.setItem(WR_AUTH_ACCESS_TOKEN, exchangeResponse.accessToken);

    try {
      const isAuthenticated = await this.checkAuthentication();
      if (!isAuthenticated) {
        throw new Error("Er is een fout gebeurd bij het inloggen.");
      }

      const url = sessionStorage.getItem(WR_AUTH_REDIRECT_URL) as string;
      router.push(url || "/");
    } catch (err) {
      this.reset();
      throw err;
    }
  },
  async logout(): Promise<void> {
    if (featureToggles.useBff) {
      let logoutUrl: string | null = null;
      try {
        logoutUrl = await BffApi.logout();
      } catch (err) {
        console.error("Logging out at the BFF failed", err);
      }

      this.reset();
      if (logoutUrl) {
        // On to ACM/IDM, to end the session there too; it sends the browser back to the portal.
        window.location.href = logoutUrl;
      } else {
        void router.push({ name: "login" });
      }
      return;
    }

    let idToken = sessionStorage.getItem(WR_AUTH_ID_TOKEN);
    if (idToken) {
      let signoutRequest = await OidcClient.instance.createSignoutRequest({
        id_token_hint: idToken,
        post_logout_redirect_uri: OidcClient.instance.settings.post_logout_redirect_uri,
      });
      this.reset();
      window.location.href = signoutRequest.url;
      return;
    }

    this.reset();
    router.push({ name: "login" });
  },
  async checkAuthentication(): Promise<boolean> {
    const userInfo = await this.getCurrentUser();
    this.loadUserFromUserInfo(userInfo);

    isAuthenticated.state = userInfo.claims.length > 0;
    return isAuthenticated.state;
  },
  async getCurrentUser(): Promise<RoadRegistry.UserInfo> {
    try {
      return featureToggles.useBff
        ? await BffApi.getAuthenticatedUser()
        : await PublicApi.Security.getAuthenticatedUser();
    } catch (err) {
      return { claims: [] };
    }
  },
  loadUserFromUserInfo(userInfo: RoadRegistry.UserInfo): void {
    const userToken = UserTokenResult.fromUserInfo(userInfo);
    if (userToken.isExpired) {
      throw new Error("Token session expired");
    }

    user.state = userToken;
  },
  userHasAnyContext(contexts: string[]): boolean {
    if (!contexts || contexts.length === 0) {
      return true;
    }

    let hasAccess = false;

    contexts.forEach((context: string) => {
      if (~user.state.contexts.indexOf(context)) {
        hasAccess = true;
      }
    });

    return hasAccess;
  },
};
