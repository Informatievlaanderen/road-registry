<template>
  <vl-page>
    <vl-main>
      <vl-layout>
        <vl-grid mod-stacked>
          <vl-column>
            <wr-h2>{{ extractTitle }}</wr-h2>
          </vl-column>

          <vl-column>
            <div v-if="!extract">
              <vl-region>
                <div v-vl-align:center>
                  <vl-loader message="Uw pagina is aan het laden" />
                </div>
              </vl-region>
            </div>
            <div v-else>
              <div v-if="downloadAvailable === false && downloadStatusMessage">
                <vl-alert :mod-error="downloadStatusMessage.error">
                  {{ downloadStatusMessage.message }}
                </vl-alert>
              </div>

              <div style="display: grid; grid-template-columns: 18rem 1fr; row-gap: 0.25rem">
                <div>Aangevraagd op:</div>
                <div>{{ formatDate(extract.aangevraagdOp) }}</div>

                <div>Status:</div>
                <div>{{ status }}</div>

                <template v-if="extract.kwaliteitsrapporten.length > 0">
                  <div>Kwaliteitsrapport(en):</div>
                  <div>
                    <div v-for="kwaliteitsrapport in extract.kwaliteitsrapporten" :key="kwaliteitsrapport.geuploadOp">
                      <a :href="kwaliteitsrapport.url" target="_blank" rel="noopener noreferrer">{{
                        formatDate(kwaliteitsrapport.geuploadOp)
                      }}</a>
                    </div>
                  </div>
                </template>
              </div>

              <div>
                <br />
                <span v-if="downloadAvailable">
                  <vl-button v-if="isDownloading" mod-loading> Download extract... </vl-button>
                  <vl-button v-else @click="downloadExtract()"> Download extract </vl-button>
                </span>
                <span v-if="canRequestExtractAgain" style="margin-left: 1rem">
                  <vl-button v-if="isSubmitting" mod-loading> Genereer extract opnieuw... </vl-button>
                  <vl-button v-else-if="uploadDisabled" mod-disabled> Genereer extract opnieuw </vl-button>
                  <vl-button v-else @click="requestExtractAgain()"> Genereer extract opnieuw </vl-button>
                </span>
                <span v-if="extract.uploadStatus" style="margin-left: 1rem">
                  <vl-button v-if="isDownloading" mod-loading> Download upload... </vl-button>
                  <vl-button v-else @click="downloadUpload()"> Download upload </vl-button>
                </span>
                <div v-if="downloadError">
                  <br />
                  <vl-alert :mod-error="true">
                    {{ downloadError }}
                  </vl-alert>
                </div>
              </div>

              <vl-alert v-if="municipalityFlow.hasGenericError" mod-error mod-small>
                <p>Er is een onverwachte fout opgetreden.</p>
              </vl-alert>
              <vl-alert v-if="municipalityFlow.validationErrors.length" mod-error title="Validatie fouten" mod-small>
                <ul>
                  <li v-for="validationError in municipalityFlow.validationErrors" :key="validationError.code">
                    {{ validationError.reason }}
                  </li>
                </ul>
              </vl-alert>

              <br />
              <div v-if="userCanUpload">
                <label class="vl-checkbox" for="upload-dry-run" v-if="inwinningUploadDryRun">
                  <input
                    class="vl-checkbox__toggle"
                    type="checkbox"
                    id="upload-dry-run"
                    v-model="uploadDryRun"
                    :disabled="uploadDisabled"
                  />
                  <span class="vl-checkbox__label" :disabled="uploadDisabled ? 'disabled' : undefined">
                    <i class="vl-checkbox__box" aria-hidden="true"></i>
                    Dry-run
                  </span>
                </label>
                <br />
                <UploadComponent
                  :download-id="downloadId"
                  :dry-run="uploadDryRun"
                  :disabled="uploadDisabled"
                  @upload-start="handleUploadStart"
                  @upload-complete="handleUploadComplete"
                />
              </div>

              <div v-if="ticketId && uploadStatus.text">
                <vl-alert
                  :title="uploadStatus.title"
                  :mod-success="uploadStatus.success"
                  :mod-warning="uploadStatus.warning"
                  :mod-error="uploadStatus.error"
                >
                  {{ uploadStatus.text }}
                </vl-alert>
              </div>

              <div v-if="fileProblems.length > 0 && !deliveryAccepted">
                <div v-for="fileProblem in fileProblems" :key="fileProblem.file">
                  <br />
                  <h3 v-if="fileProblem.file && fileProblem.file !== 'ticketId'">
                    <strong>{{ fileProblem.file.toUpperCase() }}</strong>
                  </h3>

                  <ActivityProblems :problems="fileProblem.problems" />
                </div>
              </div>

              <div v-if="summary">
                <ActivitySummary :summary="summary" />
              </div>
            </div>
          </vl-column>
        </vl-grid>
      </vl-layout>
    </vl-main>
  </vl-page>
</template>

<script lang="ts">
import { defineComponent } from "vue";
import { orderBy, uniq, uniqBy, camelCase } from "lodash";
import { PublicApi } from "../../../services";
import ActivityProblems from "../../activity/components/ActivityProblems.vue";
import ActivitySummary from "../../activity/components/ActivitySummary.vue";
import UploadComponent from "./UploadComponent.vue";
import DateFormat from "@/core/utils/date-format";
import RoadRegistry from "@/types/road-registry";
import RoadRegistryExceptions from "@/types/road-registry-exceptions";
import ValidationUtils from "@/core/utils/validation-utils";
import { featureToggles } from "@/environment";

// How often the page asks again while it waits for the extract to be ready or for the ticket to finish. Both
// take long enough that asking every second only adds calls without telling anyone anything sooner.
const PollingIntervalInMilliseconds = 5000;

const camelizeKeys: any = (obj: any) => {
  if (Array.isArray(obj)) {
    return obj.map((v) => camelizeKeys(v));
  } else if (obj != null && obj.constructor === Object) {
    return Object.keys(obj).reduce(
      (result, key) => ({
        ...result,
        [camelCase(key)]: camelizeKeys(obj[key]),
      }),
      {}
    );
  }
  return obj;
};

export default defineComponent({
  components: {
    ActivityProblems,
    ActivitySummary,
    UploadComponent,
  },
  data() {
    return {
      unmounting: false,
      trackProgress: true,
      extract: undefined as RoadRegistry.ExtractDetailsV2 | undefined,
      downloadAvailable: false as boolean,
      downloadError: "" as string,
      downloadStatusMessage: undefined as
        | {
            error: boolean;
            message: string;
          }
        | undefined,
      isDownloading: false as boolean,
      isSubmitting: false as boolean,
      ticketId: "" as string,
      ticketStatus: undefined as string | undefined,
      ticketResponseCode: 0 as number,
      fileProblems: [] as Array<any>,
      summary: undefined as any | undefined,
      municipalityFlow: {
        validationErrors: [] as RoadRegistry.ValidationError[],
        hasGenericError: false,
      },
      uploadDisabled: false,
      uploadDryRun: false,
    };
  },
  computed: {
    allowRequestExtractWhenUploaded() {
      return featureToggles.inwinningAllowRequestExtractWhenUploaded;
    },
    inwinningUploadDryRun() {
      return featureToggles.inwinningUploadDryRun;
    },
    // A new extract replaces the one the uploads were made against. That is fine for as long as none of them got
    // through the automatic checks: a rejected upload can be redone against a fresh extract. Once one did get through,
    // Datavalidatie is working on a delivery made against this extract and it has to stay - also after they turned
    // it down, which is why this does not go by the status of the latest upload.
    canRequestExtractAgain(): boolean {
      if (!this.extract || !this.downloadAvailable || this.extract.informatief || this.deliveryAccepted) {
        return false;
      }

      if (this.allowRequestExtractWhenUploaded) {
        return true;
      }

      return this.extract.uploadStatus !== "Processing" && !this.extract.heeftUploadMetGeslaagdeAutomatischeControles;
    },
    extractTitle(): string {
      return `Extract${this.extract?.informatief ? " (informatief)" : ""}${
        this.extract?.beschrijving ? `: ${this.extract?.beschrijving}` : ""
      }`;
    },
    downloadId(): string {
      return this.$route.params.downloadId as string;
    },
    // Once a delivery is accepted there is nothing left for the uploader to do: no new upload, no new extract, and no
    // validation errors to act on. That includes a delivery whose processing failed afterwards - the uploader is served
    // "AcceptedPendingProcessing" for it while Digitaal Vlaanderen is served "ProcessingFailed", because correcting it
    // is Digitaal Vlaanderen's job. Its upload ticket does carry the errors, and its extract is not closed yet - so it
    // has to be recognised by its status, not by the extract being closed.
    deliveryAccepted(): boolean {
      return (
        this.extract?.uploadStatus === "Accepted" || this.extract?.uploadStatus === "AcceptedPendingProcessing"
      );
    },
    status() {
      if (!this.extract) {
        return "";
      }

      if (this.extract.uploadStatus == "Accepted") {
        return "Goedgekeurd";
      }

      // Approved, but the road network has not taken the changes in yet.
      if (this.extract.uploadStatus == "AcceptedPendingProcessing") {
        return "Goedgekeurd (wachtend op implementatie)";
      }

      if (this.extract.gesloten) {
        return "Gesloten";
      }

      if (this.extract.uploadStatus) {
        switch (this.extract.uploadStatus) {
          case "Processing":
            return "Verwerken";
          case "AutomaticValidationFailed":
            return "Verworpen";
          case "AutomaticValidationSucceeded":
            return "Automatische controles geslaagd";
          case "ManualValidationFailed":
            return "Afgekeurd";
          // Only Digitaal Vlaanderen is served this status; the uploader is served "AcceptedPendingProcessing"
          // instead, because their delivery was approved and it is not theirs to correct.
          case "ProcessingFailed":
            return "Verworpen";
        }
      }

      switch (this.extract.downloadStatus) {
        case "Preparing":
          return "Wordt voorbereid";
        case "Available":
          return "Beschikbaar";
        case "Error":
          return "Fout";
      }

      return "";
    },
    uploadStatus(): {
      success: boolean;
      warning: boolean;
      error: boolean;
      title: string;
      text: string;
    } {
      const status = {
        success: false,
        warning: false,
        error: false,
        title: "",
        text: "",
      };

      if (this.extract?.uploadStatus === "AutomaticValidationSucceeded") {
        status.title = "";
        status.text =
          "Er lopen momenteel scherm- en terreincontroles voor deze levering. Gedurende deze controlefase kan er geen nieuw archief opgeladen worden.";
        return status;
      }

      switch (this.ticketResponseCode) {
        case 0:
          break;
        case 400:
          // show only fileProblems
          break;
        case 404:
          status.error = true;
          status.title = "Fout";
          status.text = "Het extractaanvraag werd niet gevonden.";
          break;
        case 500:
          status.error = true;
          status.title = "Technische storing";
          status.text = "Er was een probleem bij het opladen - er is een onbekende fout gebeurd.";
          break;
        case 999:
          status.error = true;
          status.title = "Technische storing";
          status.text = "Oplading wordt verwerkt, maar er is een probleem bij de opvolging.";
          break;
        case 1000:
        case 1001:
          status.title = "";
          status.text = "Extract wordt aangemaakt.";
          break;
        case 1002: // extract is beschikbaar
          break;
        case 1100:
        case 1101:
          status.title = "";
          status.text = "Oplading is succesvol ontvangen, bezig met verwerking.";
          break;
        case 1102:
          status.success = true;
          status.title = "Gelukt!";
          status.text = "Oplading is gelukt en de wijzigingen zijn aanvaard.";
          break;
        case 1103:
          status.success = true;
          status.title = "Gelukt!";
          status.text = "Oplading is gelukt maar er zijn geen wijzigingen gevonden.";
          break;
        default:
          status.error = true;
          status.title = "Technische storing";
          status.text = "Er is een onbekende fout opgetreden.";
          break;
      }

      return status;
    },
    userCanUpload() {
      return (
        featureToggles.inwinningUpload &&
        !this.extract?.informatief &&
        this.downloadAvailable &&
        !this.extract?.gesloten &&
        this.extract?.gedownloadOp &&
        this.extract?.uploadStatus !== "Processing" &&
        this.extract?.uploadStatus !== "AutomaticValidationSucceeded" &&
        !this.deliveryAccepted
      );
    },
  },
  async mounted() {
    await this.waitUntilExtractDetailsIsAvailable();
    await this.waitForTicketComplete();
    await this.loadExtractDetails();
  },
  unmounted() {
    this.trackProgress = false;
    this.unmounting = true;
  },
  methods: {
    async waitUntilExtractDetailsIsAvailable(): Promise<void> {
      while (true) {
        await this.loadExtractDetails();

        if (this.downloadAvailable || this.ticketId || this.unmounting) {
          break;
        }

        await new Promise((resolve) => setTimeout(resolve, PollingIntervalInMilliseconds));
      }
    },
    formatDate(dateString: undefined | string): string {
      if (!dateString) {
        return "";
      }
      return DateFormat.format(dateString);
    },
    async loadExtractDetails(ticketId?: string): Promise<void> {
      if (this.unmounting) {
        return;
      }

      try {
        let details = await PublicApi.Extracts.V2.getDetails(this.downloadId);
        this.extract = details;
        this.ticketId = ticketId || details.ticketId;
        this.downloadAvailable = details.downloadStatus == "Available";
        this.downloadStatusMessage =
          details.downloadStatus == "Available"
            ? {
                error: false,
                message: "",
              }
            : details.downloadStatus == "Error"
              ? {
                  error: true,
                  message: "Er was een probleem bij het aanmaken van het extract, gelieve een nieuwe aan te vragen.",
                }
              : undefined;
      } catch (err: any) {
        console.error("Error getting extract details", err);

        this.downloadAvailable = false;
        if (err?.response?.status === 404) {
          // nog niet beschikbaar
        } else if (err?.response?.status === 410) {
          this.downloadStatusMessage = {
            error: true,
            message: "Het extract is niet langer beschikbaar.",
          };
        } else {
          this.downloadStatusMessage = {
            error: true,
            message: "Er is een probleem bij het ophalen van de extract details.",
          };
        }
      }
    },
    async waitForTicketComplete(): Promise<void> {
      if (!this.ticketId || this.unmounting) {
        return;
      }

      this.trackProgress = true;

      try {
        while (this.trackProgress && !this.unmounting) {
          try {
            let ticketResult = await PublicApi.Ticketing.get(this.ticketId);
            this.ticketStatus = ticketResult.status;

            if (ticketResult.metadata.action === "Upload") {
              this.handleTicketForUpload(ticketResult);
            } else {
              this.handleTicketForDownload(ticketResult);
            }
          } catch (err: any) {
            if (!this.handle400Or404Error(err)) {
              console.error("Error getting ticket details", err);
              this.ticketResponseCode = 999;
            }
            return;
          }

          await new Promise((resolve) => setTimeout(resolve, PollingIntervalInMilliseconds));
        }
      } catch (err: any) {
        if (!this.handle400Or404Error(err)) {
          this.ticketResponseCode = 500;
          return;
        }
      }
    },
    handleTicketForDownload(ticketResult: RoadRegistry.TicketDetails): void {
      switch (ticketResult.status) {
        case "created":
          this.ticketResponseCode = 1000;
          break;
        case "pending":
          this.ticketResponseCode = 1001;
          break;
        case "complete":
          this.trackProgress = false;
          this.ticketResponseCode = 1002;
          break;
        case "error":
          {
            this.trackProgress = false;
            let ticketError = JSON.parse(ticketResult.result.json);
            let errors = [ticketError, ...(ticketError.Errors ?? [])];
            errors = uniqBy(errors, (x) => `${x.ErrorCode}_${x.ErrorMessage}`);
            let problems = errors.map((error) => {
              let codeParts = (error.ErrorCode ?? "").split("_");
              let file = codeParts.length > 1 ? codeParts[0] : null;
              let code = codeParts.length > 1 ? codeParts[1] : codeParts[0];
              let severity = code.startsWith("Warning") ? "Warning" : "Error";
              let text = error.ErrorMessage;
              return { file, code, severity, text };
            });
            let fileProblems = uniq(problems.map((x) => x.file)).map((file) => {
              return {
                file,
                problems: orderBy(
                  problems.filter((p) => p.file === file),
                  "severity"
                ),
              };
            });

            this.ticketResponseCode = 400;
            this.fileProblems = fileProblems;
          }
          break;
      }
    },
    handleTicketForUpload(ticketResult: RoadRegistry.TicketDetails): void {
      switch (ticketResult.status) {
        case "created":
          this.uploadDisabled = true;
          this.ticketResponseCode = 1100;
          break;
        case "pending":
          this.uploadDisabled = true;
          this.ticketResponseCode = 1101;

          if (ticketResult.result && ticketResult.result.json) {
            let pendingResult = camelizeKeys(JSON.parse(ticketResult.result.json));
            if (pendingResult.status !== this.extract!.uploadStatus) {
              this.loadExtractDetails();
            }
          }

          break;
        case "complete":
          {
            this.uploadDisabled = false;
            this.trackProgress = false;
            let uploadResult = camelizeKeys(JSON.parse(ticketResult.result.json));

            this.ticketResponseCode = 1102;
            this.summary = uploadResult.summary;
          }
          break;
        case "error":
          {
            this.uploadDisabled = false;
            this.trackProgress = false;
            let ticketError = JSON.parse(ticketResult.result.json);
            let errors = ticketError.Errors?.length > 0 ? [...ticketError.Errors] : [ticketError];

            errors = uniqBy(errors, (x) => `${x.ErrorCode}_${x.ErrorMessage}`);
            let problems = errors.map((error) => {
              let file = null;
              if (error.ErrorContext) {
                if (error.ErrorContext["Bestand"]) {
                  file = error.ErrorContext["Bestand"];
                } else if (error.ErrorContext["OngelijkGrondseKruisingId"]) {
                  file = `Ongelijkgrondse kruising ${error.ErrorContext["OngelijkGrondseKruisingId"]}`;
                } else if (error.ErrorContext["GelijkGrondseKruisingId"]) {
                  file = `Gelijkgrondse kruising ${error.ErrorContext["GelijkGrondseKruisingId"]}`;
                } else if (error.ErrorContext["WegsegmentId"]) {
                  file = `Wegsegment ${error.ErrorContext["WegsegmentId"]}`;
                  let tempIds = error.ErrorContext["WegsegmentTempIds"];
                  if (tempIds) {
                    file += ` (WS_TEMPID ${tempIds})`;
                  }
                } else if (error.ErrorContext["WegknoopId"]) {
                  file = `Wegknoop ${error.ErrorContext["WegknoopId"]}`;
                }
              }
              let code = error.ErrorCode ?? "";
              let severity = code.startsWith("Warning") ? "Warning" : "Error";
              let text = error.ErrorMessage;
              return { file, code, severity, text };
            });
            let fileProblems = uniq(problems.map((x) => x.file)).map((file) => {
              return {
                file,
                problems: orderBy(
                  problems.filter((p) => p.file === file),
                  "severity"
                ),
              };
            });

            this.ticketResponseCode = 400;
            this.fileProblems = fileProblems;
          }
          break;
      }
    },
    handle400Or404Error(err: any): boolean {
      if (err?.response?.status === 400) {
        let validationErrors = err?.response?.data?.validationErrors;
        let fileProblems = Object.keys(validationErrors).map((key) => {
          let problems = validationErrors[key].map((validationError: any) => ({
            severity: (validationError.code ?? "").startsWith("Warning") ? "Warning" : "Error",
            text: validationError.reason,
          }));
          problems = orderBy(problems, "severity");

          return {
            file: key,
            problems,
          };
        });

        this.ticketResponseCode = 400;
        this.fileProblems = fileProblems;
        return true;
      }

      if (err?.response?.status === 404) {
        this.ticketResponseCode = 404;
        return true;
      }

      return false;
    },
    async downloadExtract(): Promise<void> {
      this.downloadError = "";
      this.isDownloading = true;
      try {
        await PublicApi.Extracts.V2.downloadExtract(this.downloadId);

        if (!this.extract?.gedownloadOp) {
          await this.loadExtractDetails();
        }
      } catch (err: any) {
        console.error("Error downloading extract", err);
        if (err?.response?.status === 404) {
          this.downloadError = "Het extract is nog niet beschikbaar.";
        } else if (err?.response?.status === 410) {
          this.downloadError = "Het extract is niet langer beschikbaar.";
        } else {
          this.downloadError = "Er is een probleem bij het downloaden van het extract.";
        }
      } finally {
        this.isDownloading = false;
      }
    },
    async requestExtractAgain(): Promise<void> {
      this.isSubmitting = true;
      try {
        let niscode = this.extract!.externeId.replace("INWINNING_", "");
        const requestData: RoadRegistry.ExtractDownloadaanvraagPerNisCodeBody = {
          nisCode: niscode,
          beschrijving: this.extract!.beschrijving,
          informatief: this.extract!.informatief,
        };

        let downloadExtractResponse = await PublicApi.Inwinning.requestExtract(requestData);

        this.extract = undefined;
        this.$router.push({
          name: "inwinningExtractDetails",
          params: { downloadId: downloadExtractResponse.downloadId },
        });
        this.$emit("reload");
      } catch (exception) {
        if (exception instanceof RoadRegistryExceptions.BadRequestError) {
          this.municipalityFlow.validationErrors = ValidationUtils.convertValidationErrorsToArray(
            exception.error.validationErrors
          );
        } else {
          console.error("Submit municipality failed", exception);
          this.municipalityFlow.hasGenericError = true;
        }
        this.isSubmitting = false;
      }
    },
    async downloadUpload(): Promise<void> {
      this.isDownloading = true;
      try {
        await PublicApi.Extracts.V2.downloadUpload(this.downloadId);
      } catch (err: any) {
        console.error("Error downloading upload", err);
        if (err?.response?.status === 404) {
          this.downloadError = "De upload is nog niet beschikbaar.";
        } else if (err?.response?.status === 410) {
          this.downloadError = "De upload is niet langer beschikbaar.";
        } else {
          this.downloadError = "Er is een probleem bij het downloaden van de upload.";
        }
      } finally {
        this.isDownloading = false;
      }
    },
    resetUploadFeedback() {
      this.ticketId = "";
      this.ticketResponseCode = 0;
      this.fileProblems = [];
      this.summary = null;
    },
    handleUploadStart() {
      this.resetUploadFeedback();
    },
    async handleUploadComplete(args: any) {
      this.ticketId = args.ticketId;
      this.uploadDisabled = true;
      await this.waitForTicketComplete();
      await this.loadExtractDetails();
    },
  },
});
</script>
