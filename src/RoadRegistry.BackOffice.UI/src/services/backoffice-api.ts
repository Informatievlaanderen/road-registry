import apiClient, { AxiosHttpApiClient, convertError } from "./api-client";
import RoadRegistry from "@/types/road-registry";
import axios from "axios";
import { trimEnd } from "lodash";
import { featureToggles, API_OLDENDPOINT } from "@/environment";
import { downloadFile } from "@/core/utils/file-utils";
import BffApi from "./bff-api";

const directApiEndpoint = trimEnd(API_OLDENDPOINT, "/");
// With the BFF switched on every call of the portal goes through it.
const apiEndpoint = featureToggles.useBff
  ? BffApi.endpoint
  : trimEnd(featureToggles.useDirectApiCalls ? directApiEndpoint : "/roads", "/");

export const BackOfficeApi = {
  ChangeFeed: {
    getHead: async (maxEntryCount: number, filter?: string): Promise<RoadRegistry.GetHeadApiResponse> => {
      const path = `${apiEndpoint}/v1/changefeed/head`;
      const response = await apiClient.get<RoadRegistry.GetHeadApiResponse>(path, { maxEntryCount, filter });
      return response.data as RoadRegistry.GetHeadApiResponse;
    },
    getContent: async (id: number) => {
      const path = `${apiEndpoint}/v1/changefeed/entry/${id}/content`;
      const response = await apiClient.get<RoadRegistry.ChangeFeedContent>(path);
      return response.data;
    },
    getNext: async (afterEntry?: number, maxEntryCount?: number, filter?: string) => {
      const path = `${apiEndpoint}/v1/changefeed/next`;
      const response = await apiClient.get<RoadRegistry.GetHeadApiResponse>(path, {
        afterEntry,
        maxEntryCount,
        filter,
      });
      return response.data;
    },
    getPrevious: async (beforeEntry?: number, maxEntryCount?: number, filter?: string) => {
      const path = `${apiEndpoint}/v1/changefeed/previous`;
      const response = await apiClient.get<RoadRegistry.GetHeadApiResponse>(path, {
        beforeEntry,
        maxEntryCount,
        filter,
      });
      return response.data;
    },
  },
  Extracts: {
    V2: {
      requestExtractByContour: async (
        downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerContourBody
      ): Promise<RoadRegistry.RequestExtractResponse> => {
        const path = `${apiEndpoint}/v1/extracten/downloadaanvragen/percontour`;

        try {
          const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, downloadRequest);
          return {
            downloadId: response.data.downloadId,
            ticketUrl: response.headers.location,
          };
        } catch (exception) {
          throw convertError(exception);
        }
      },
      requestExtractByFile: async (
        downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerBestandBody
      ): Promise<RoadRegistry.RequestExtractResponse> => {
        const path = `${apiEndpoint}/v1/extracten/downloadaanvragen/perbestand`;

        const data = new FormData();
        data.append("beschrijving", downloadRequest.beschrijving);
        data.append("informatief", downloadRequest.informatief.toString());
        downloadRequest.bestanden.forEach((file) => {
          data.append("bestanden", file, file.name);
        });

        try {
          const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, data);
          return {
            downloadId: response.data.downloadId,
            ticketUrl: response.headers.location,
          };
        } catch (exception) {
          throw convertError(exception);
        }
      },
      requestExtractByNisCode: async (
        downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerNisCodeBody
      ): Promise<RoadRegistry.RequestExtractResponse> => {
        try {
          const path = `${apiEndpoint}/v1/extracten/downloadaanvragen/perniscode`;
          const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, downloadRequest);
          return {
            downloadId: response.data.downloadId,
            ticketUrl: response.headers.location,
          };
        } catch (exception) {
          throw convertError(exception);
        }
      },

      getOverlappingExtractsByNisCode: async (
        nisCode: string
      ): Promise<RoadRegistry.ListOverlappingExtractsResponse> => {
        const request = {
          nisCode,
        } as RoadRegistry.ListOverlappingExtractsByNisCodeRequest;
        const path = `${apiEndpoint}/v1/extracten/overlapping/perniscode`;
        const response = await apiClient.post<RoadRegistry.ListOverlappingExtractsResponse>(path, request);
        return response.data;
      },
      getOverlappingExtractsByContour: async (
        contour: string
      ): Promise<RoadRegistry.ListOverlappingExtractsResponse> => {
        const request = {
          contour,
        } as RoadRegistry.ListOverlappingExtractsByContourRequest;
        const path = `${apiEndpoint}/v1/extracten/overlapping/percontour`;
        const response = await apiClient.post<RoadRegistry.ListOverlappingExtractsResponse>(path, request);
        return response.data;
      },

      getList: async (eigenExtracten: boolean, page: number): Promise<RoadRegistry.ExtractListResponse> => {
        const path = `${apiEndpoint}/v1/extracten`;
        const response = await apiClient.get<RoadRegistry.ExtractListResponse>(path, {
          eigenExtracten: eigenExtracten,
          page: page || undefined,
        });
        return response.data;
      },
      getDetails: async (downloadId: string): Promise<RoadRegistry.ExtractDetailsV2> => {
        const path = `${apiEndpoint}/v1/extracten/${downloadId}`;
        const response = await apiClient.get<RoadRegistry.ExtractDetailsV2>(path);
        return response.data;
      },
      downloadExtract: async (downloadId: string): Promise<void> => {
        const path = `${apiEndpoint}/v1/extracten/${downloadId}/download`;
        const response = await apiClient.get<RoadRegistry.DownloadExtractResponse>(path);
        downloadFile(response.data.downloadUrl, `${downloadId}.zip`);
      },
      downloadUpload: async (downloadId: string): Promise<void> => {
        const path = `${apiEndpoint}/v1/extracten/${downloadId}/upload`;
        const response = await apiClient.get<RoadRegistry.DownloadUploadResponse>(path);
        downloadFile(response.data.downloadUrl, response.data.fileName);
      },
      upload: async (
        downloadId: string,
        file: Blob,
        filename: string
      ): Promise<RoadRegistry.UploadPresignedUrlResponse | null> => {
        const path = `${apiEndpoint}/v1/extracten/${downloadId}/upload`;
        const response = await apiClient.post<RoadRegistry.UploadPresignedUrlResponse>(path);

        const data = new FormData();
        if (response.data.uploadUrlFormData) {
          for (const key in response.data.uploadUrlFormData) {
            data.append(key, response.data.uploadUrlFormData[key]);
          }
        }
        data.append("file", file, filename);

        const awsHttp = axios.create();
        const uploadFileResponse = await awsHttp.post(response.data.uploadUrl, data);

        const status = uploadFileResponse.status as any;
        if (status !== 204) {
          return null;
        }
        return response.data;
      },
      close: async (downloadId: string): Promise<RoadRegistry.CloseExtractResponse> => {
        const path = `${apiEndpoint}/v1/extracten/${downloadId}/sluit`;
        const response = await apiClient.post(path);
        return {
          ticketUrl: response.headers.location,
        };
      },
    },
    // Aanvragen in het hernieuwde datamodel. Enkel de drie downloadaanvragen verschillen; al de rest van het extract
    // (details, download, upload, sluiten) loopt langs V2, dat niet naar het datamodel kijkt.
    V3: {
      requestExtractByContour: async (
        downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerContourBody
      ): Promise<RoadRegistry.RequestExtractResponse> => {
        const path = `${apiEndpoint}/v2/extracten/downloadaanvragen/percontour`;

        try {
          const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, downloadRequest);
          return {
            downloadId: response.data.downloadId,
            ticketUrl: response.headers.location,
          };
        } catch (exception) {
          throw convertError(exception);
        }
      },
      requestExtractByFile: async (
        downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerBestandBody
      ): Promise<RoadRegistry.RequestExtractResponse> => {
        const path = `${apiEndpoint}/v2/extracten/downloadaanvragen/perbestand`;

        const data = new FormData();
        data.append("beschrijving", downloadRequest.beschrijving);
        data.append("informatief", downloadRequest.informatief.toString());
        downloadRequest.bestanden.forEach((file) => {
          data.append("bestanden", file, file.name);
        });

        try {
          const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, data);
          return {
            downloadId: response.data.downloadId,
            ticketUrl: response.headers.location,
          };
        } catch (exception) {
          throw convertError(exception);
        }
      },
      requestExtractByNisCode: async (
        downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerNisCodeBody
      ): Promise<RoadRegistry.RequestExtractResponse> => {
        try {
          const path = `${apiEndpoint}/v2/extracten/downloadaanvragen/perniscode`;
          const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, downloadRequest);
          return {
            downloadId: response.data.downloadId,
            ticketUrl: response.headers.location,
          };
        } catch (exception) {
          throw convertError(exception);
        }
      },
    },
  },
  Inwinningsstatus: {
    getGemeente: async (nisCode: string): Promise<RoadRegistry.GemeenteInwinningsstatus> => {
      const path = `${apiEndpoint}/v1/inwinningsstatus/gemeente/${nisCode}`;
      const response = await apiClient.get<RoadRegistry.GemeenteInwinningsstatus>(path);
      return response.data;
    },
  },
  Inwinning: {
    getNisCodes: async (): Promise<string[]> => {
      const path = `${apiEndpoint}/v1/inwinning/niscodes`;
      const response = await apiClient.get<string[]>(path);
      return response.data;
    },
    requestExtract: async (
      downloadRequest: RoadRegistry.ExtractDownloadaanvraagPerNisCodeBody
    ): Promise<RoadRegistry.RequestExtractResponse> => {
      try {
        const path = `${apiEndpoint}/v1/inwinning/downloadaanvraag`;
        const response = await apiClient.post<RoadRegistry.ExtractDownloadaanvraagResponse>(path, downloadRequest);
        return {
          downloadId: response.data.downloadId,
          ticketUrl: response.headers.location,
        };
      } catch (exception) {
        throw convertError(exception);
      }
    },
    getList: async (): Promise<RoadRegistry.ExtractListResponse> => {
      const path = `${apiEndpoint}/v1/inwinning/extracten`;
      const response = await apiClient.get<RoadRegistry.ExtractListResponse>(path);
      return response.data;
    },
    upload: async (
      downloadId: string,
      file: Blob,
      filename: string,
      dryRun: boolean
    ): Promise<RoadRegistry.UploadPresignedUrlResponse | null> => {
      let path = `${apiEndpoint}/v1/inwinning/${downloadId}/upload`;
      if (dryRun) {
        path += "?dryRun=true";
      }
      const response = await apiClient.post<RoadRegistry.UploadPresignedUrlResponse>(path);

      const data = new FormData();
      if (response.data.uploadUrlFormData) {
        for (const key in response.data.uploadUrlFormData) {
          data.append(key, response.data.uploadUrlFormData[key]);
        }
      }
      data.append("file", file, filename);

      const awsHttp = axios.create();
      const uploadFileResponse = await awsHttp.post(response.data.uploadUrl, data);

      const status = uploadFileResponse.status as any;
      if (status !== 204) {
        return null;
      }
      return response.data;
    },
  },
  Information: {
    getInformation: async (): Promise<RoadRegistry.RoadNetworkInformationResponse> => {
      const path = `${apiEndpoint}/v1/information`;
      const response = await apiClient.get<RoadRegistry.RoadNetworkInformationResponse>(path);
      return response.data;
    },
    postValidateWkt: async (wkt: string): Promise<RoadRegistry.ValidateWktResponse> => {
      const path = `${apiEndpoint}/v1/information/validate-wkt`;
      const response = await apiClient.post(path, { contour: wkt });
      return response.data;
    },
  },
  Security: {
    getInfo: async (): Promise<RoadRegistry.SecurityInfo> => {
      const path = `${apiEndpoint}/v1/security/info`;
      const response = await apiClient.get<RoadRegistry.SecurityInfo>(path);
      return response.data;
    },
    getExchangeCode: async (
      code: string,
      verifier: string,
      redirectUri: string
    ): Promise<RoadRegistry.CodeExchangeResponse> => {
      const path = `${apiEndpoint}/v1/security/exchange?code=${code}&verifier=${verifier}&redirectUri=${redirectUri}`;
      const response = await apiClient.get<RoadRegistry.CodeExchangeResponse>(path);
      return response.data;
    },
    getAuthenticatedUser: async (): Promise<RoadRegistry.UserInfo> => {
      const apiClient = new AxiosHttpApiClient({
        noRedirectOnUnauthorized: true,
      });
      const path = `${apiEndpoint}/v1/security/user`;
      const response = await apiClient.get<RoadRegistry.UserInfo>(path);
      return response.data;
    },
  },
};
export default BackOfficeApi;
