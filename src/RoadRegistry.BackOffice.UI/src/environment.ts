export const WR_ENV = window.WR_ENV || process.env.VUE_APP_WR_ENV;
export const API_VERSION = window.API_VERSION || process.env.VUE_APP_API_VERSION;
export const API_ENDPOINT = window.API_ENDPOINT || process.env.VUE_APP_API_ENDPOINT;
export const API_OLDENDPOINT = window.API_OLDENDPOINT || process.env.VUE_APP_API_OLDENDPOINT;
export const DOWNLOAD_WEGENREGISTER_URL =
  window.DOWNLOAD_WEGENREGISTER_URL || process.env.VUE_APP_DOWNLOAD_WEGENREGISTER_URL;
export const BFF_ENDPOINT: string = window.BFF_ENDPOINT || process.env.VUE_APP_BFF_ENDPOINT || "";

export const featureToggles = {
  // Logging in with ACM/IDM goes through the BFF, which keeps the tokens; the browser only gets a session cookie.
  // Off: the portal logs in itself and keeps the tokens in sessionStorage, as before.
  useBff: `${window.featureToggles?.useBff ?? process.env.VUE_APP_FEATURETOGGLES_USEBFF}` === "true",
  useAcmIdm: `${window.featureToggles?.useAcmIdm ?? process.env.VUE_APP_FEATURETOGGLES_USEACMIDM}` === "true",
  useDirectApiCalls:
    `${window.featureToggles?.useDirectApiCalls ?? process.env.VUE_APP_FEATURETOGGLES_USEDIRECTAPICALLS}` === "true",
  useOverlapCheck:
    `${window.featureToggles?.useOverlapCheck ?? process.env.VUE_APP_FEATURETOGGLES_USEOVERLAPCHECK}` === "true",
  inwinningAllowRequestExtractWhenUploaded:
    `${window.featureToggles?.inwinningAllowRequestExtractWhenUploaded ?? process.env.VUE_APP_FEATURETOGGLES_INWINNINGALLOWREQUESTEXTRACTWHENUPLOADED}` ===
    "true",
  inwinningUploadDryRun:
    `${window.featureToggles?.inwinningUploadDryRun ?? process.env.VUE_APP_FEATURETOGGLES_INWINNINGUPLOADDRYRUN}` ===
    "true",
  inwinningUpload:
    `${window.featureToggles?.inwinningUpload ?? process.env.VUE_APP_FEATURETOGGLES_INWINNINGUPLOAD}` === "true",
  useDomainV2BijhoudingExtract:
    `${window.featureToggles?.useDomainV2BijhoudingExtract ?? process.env.VUE_APP_FEATURETOGGLES_USEDOMAINV2BIJHOUDINGEXTRACT}` ===
    "true",
};
