import axios, { AxiosInstance, Method } from "axios";
import RoadRegistry from "@/types/road-registry";
import RoadRegistryExceptions from "@/types/road-registry-exceptions";
import { AuthService } from "@/auth";
import router from "@/router";
import { featureToggles } from "@/environment";
import { downloadFile } from "@/core/utils/file-utils";
import { reactive } from "vue";

export interface IApiClient {
  get<T = any>(url: string, query?: any, headers?: any, config?: any): Promise<IApiResponse<T>>;
  delete(url: string, headers?: any): Promise<IApiResponse>;
  post<T = any>(url: string, data?: any, headers?: any, config?: any, query?: any): Promise<IApiResponse<T>>;
  put<T = any>(url: string, data?: any, headers?: any): Promise<IApiResponse<T>>;
  patch<T = any>(url: string, data?: any, headers?: any): Promise<IApiResponse<T>>;
  download(mimetype: string, filename: string, url: string, method: Method, query?: any, headers?: any): Promise<void>;
}

export interface IApiResponse<T = any> {
  data: T;
  status: number;
  statusText: string;
  headers: any;
  config: any;
  request?: any;
}

export const apiStats = reactive({
  pendingRequests: 0,
});

export class AxiosHttpApiClientOptions {
  public noRedirectOnUnauthorized = false;
}

// A 429 is the API asking us to slow down, not a call that went wrong, so it is sent again after a wait rather than
// handed to the caller as an error - and again, for as long as the answer stays 429. Nothing of this shows: as far as
// the rest of the application is concerned the request is simply still pending.
const tooManyRequestsStatusCode = 429;
const tooManyRequestsRetryDelayInMs = 1000;

// Set on the request that is being made again, so it is not counted as a second pending request.
type RetriedRequestConfig = { isRetryAfterTooManyRequests?: boolean };

// On a 401 of its own the BFF says there is no session (any more). A 401 without it comes from the API behind the BFF:
// the session is fine, so logging in again would only bring the user back to the same 401.
const bffNoSessionHeader = "x-bff-session";
const bffNoSessionHeaderValue = "none";

// Whether a failed call means the user has to log in (again).
const isReasonToLogin = (error: any): boolean => {
  const status = error.response?.status;
  if (featureToggles.useBff && status == 401) {
    return error.response?.headers?.[bffNoSessionHeader] === bffNoSessionHeaderValue;
  }

  return status == 401 || status == 403;
};

const delay = (milliseconds: number) => new Promise((resolve) => setTimeout(resolve, milliseconds));

const createAxiosInstance = (options?: AxiosHttpApiClientOptions) => {
  const http = axios.create();

  http.interceptors.request.use((config: any) => {
    config.withCredentials = !featureToggles.useDirectApiCalls;
    const apiKey = AuthService.getApiKey();
    if (apiKey) {
      config.headers["x-api-key"] = apiKey;
    } else if (featureToggles.useBff) {
      // The call goes to the BFF, which knows the user by the session cookie: the browser has to be told to send that
      // cookie along to another origin. There is no token to add, the portal does not have one.
      config.withCredentials = true;
      // The BFF refuses calls without this header. Another site cannot add it to a request it makes the browser do,
      // so it proves the call comes from the portal.
      config.headers["X-Requested-With"] = "XMLHttpRequest";
    } else {
      const token = AuthService.getAccessToken();
      if (token) {
        config.headers["Authorization"] = `JwtBearer ${token}`;
      } else {
        console.warn("No ApiKey or Token found");
      }
    }
    return config;
  });

  http.interceptors.request.use(
    (config) => {
      // A call being made again after a 429 was counted when it was first made. It is one request that has not come
      // back yet, not a second one.
      if (!(config as RetriedRequestConfig).isRetryAfterTooManyRequests) {
        apiStats.pendingRequests++;
      }
      return config;
    },
    (error) => {
      return Promise.reject(error);
    }
  );

  http.interceptors.response.use(
    (response) => {
      apiStats.pendingRequests--;
      return response;
    },
    async (error) => {
      if (error.response?.status === tooManyRequestsStatusCode && error.config) {
        // Deliberately not taken out of the pending count, neither now nor for the wait that follows: from the
        // outside this is one request that has not come back yet, and a counter that dropped to zero for a second
        // would take whatever hangs off it - a spinner, a disabled button - down with it.
        (error.config as RetriedRequestConfig).isRetryAfterTooManyRequests = true;

        await delay(tooManyRequestsRetryDelayInMs);
        return http.request(error.config);
      }

      apiStats.pendingRequests--;

      if (options?.noRedirectOnUnauthorized !== true) {
        if (isReasonToLogin(error)) {
          if (featureToggles.useBff) {
            // The session at the BFF is gone. Without this the portal keeps showing the user as logged in, on the
            // login page.
            AuthService.reset();
          }

          const currentRoute = router.currentRoute.value;
          const redirect = currentRoute?.name === "login" ? currentRoute?.query?.redirect : currentRoute?.fullPath;
          void router.push({
            name: "login",
            query: { redirect },
          });

          // The user is on their way to the login page, and the page that made this call is going away with them. It
          // has nothing left to do with the failure, so it is not handed one: the call simply never comes back.
          // Handing it on would show as an error nobody catches.
          return new Promise(() => undefined);
        }

        console.info(error);
      }

      return Promise.reject(error);
    }
  );

  return http;
};

export class AxiosHttpApiClient implements IApiClient {
  private axios: AxiosInstance;

  constructor(options?: AxiosHttpApiClientOptions) {
    this.axios = createAxiosInstance(options);
  }

  public async get<T = any>(url: string, query?: any, headers?: any): Promise<IApiResponse<T>> {
    return await this.axios.get<T>(url, Object.assign({}, { params: query, headers }));
  }
  public async download(
    mimetype: string,
    filename: string,
    url: string,
    method: Method = "GET",
    query?: any,
    headers?: any
  ) {
    const response = await this.axios({
      url,
      headers,
      method,
      params: query,
      responseType: "blob",
    });
    const blob = new Blob([response.data], { type: mimetype });
    const downloadUrl = window.URL.createObjectURL(blob);
    downloadFile(downloadUrl, filename);
  }
  public async delete(url: string, headers?: any): Promise<IApiResponse> {
    return await this.axios.delete(url, { headers });
  }
  public async post<T = any>(url: string, data?: any, headers?: any, query?: any): Promise<IApiResponse<T>> {
    return await this.axios.post<T>(url, data, Object.assign({}, { params: query, headers }));
  }
  public async put<T = any>(url: string, data?: any, headers?: any): Promise<IApiResponse<T>> {
    return await this.axios.put<T>(url, data, { headers });
  }
  public async patch<T = any>(url: string, data?: any, headers?: any): Promise<IApiResponse<T>> {
    return await this.axios.patch<T>(url, data, { headers });
  }
}

export const convertError = (exception: any) => {
  if (axios.isAxiosError(exception)) {
    const response = exception?.response;
    if (response && response.status === 400) {
      // HTTP Bad Request
      const error = response?.data as RoadRegistry.BadRequestResponse;
      return new RoadRegistryExceptions.BadRequestError(error);
    }
  }

  return exception;
};

export const apiClient = new AxiosHttpApiClient() as IApiClient;
export default apiClient;
