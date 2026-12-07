<template>
  <div>
    <wr-h2>Wizard extract downloaden</wr-h2>
    <div class="vl-typography">
      <p>Volg de stappen hieronder om een extract van het Wegenregister te downloaden.</p>

      <div v-if="currentStep == steps.Step1">
        <h3>Stap 1: gemeentecontour of eigen contour?</h3>
        <p>
          Wenst u een extract ter grootte van een gemeente, of een extract ter grootte van een willekeurige contour in
          WKT-formaat?
        </p>
        <vl-action-group>
          <vl-button @click="currentStep = steps.Step2_Municipality">Gemeentecontour</vl-button>
          <vl-button @click="currentStep = steps.Step2_Contour">Eigen contour</vl-button>
        </vl-action-group>
      </div>

      <div v-else-if="currentStep == steps.Step2_Municipality">
        <h3>Stap 2: Details van de contour</h3>
        <div class="vl-form-grid vl-form-grid--is-stacked">
          <div class="vl-form-col--12-12">
            <label for="select-municipality" class="vl-form__label __field__label"
              >Vul hieronder de gemeente in waarvoor u de contour wenst op te halen</label
            >
          </div>
          <div class="vl-form-col--3-12">
            <select
              id="select-municipality"
              class="vl-select--block vl-select vl-select--block"
              v-model="municipalityFlow.nisCode"
            >
              <option
                v-for="municipality in municipalities"
                :key="municipality.identificator.objectId"
                :value="municipality.identificator.objectId"
              >
                {{ municipality.gemeentenaam.geografischeNaam.spelling }}
              </option>
            </select>
          </div>
          <div class="vl-form-col--9-12"></div>
          <vl-action-group>
            <vl-button @click="currentStep = steps.Step1">Vorige</vl-button>
            <vl-button v-if="municipalityFlow.nisCode == ''" mod-disabled>Volgende</vl-button>
            <vl-button v-else @click="currentStep = steps.Step3_Municipality">Volgende</vl-button>
          </vl-action-group>
        </div>
      </div>

      <div v-else-if="currentStep == steps.Step3_Municipality">
        <h3>Stap 3: Beschrijving van het extract</h3>
        <div class="vl-form-grid vl-form-grid--is-stacked">
          <div class="vl-form-col--12-12">
            <p>Wenst u een oplading uit te voeren voor deze extractaanvraag?</p>
          </div>
          <div class="vl-form-col--12-12">
            <label>
              <input
                v-model="municipalityFlow.isInformative"
                type="radio"
                :value="false"
                @input="municipalityFlowUserSelectedIsInformative(false)"
              />
              Ja, ik wens een oplading uit te voeren
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <label>
              <input
                v-model="municipalityFlow.isInformative"
                type="radio"
                :value="true"
                @input="municipalityFlowUserSelectedIsInformative(true)"
              />
              Nee, ik vraag een informatief extract aan
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <label for="municipality-description" class="vl-form__label __field__label">
              Geef een beschrijving op van het extract.
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <vl-textarea
              id="municipality-description"
              cols="200"
              rows="4"
              v-model="municipalityFlow.description"
              mod-block
            ></vl-textarea>
            <div v-if="!isDescriptionValid(municipalityFlow.description)">
              <vl-alert mod-warning mod-small>
                Gelieve een beschrijving mee te geven van minimaal 5 en maximaal 250 karakters. Enkel letters, cijfers,
                spaties en de leestekens - _ . , ( ) ' / : zijn toegelaten, en de beschrijving mag niet beginnen met = +
                - of @.
              </vl-alert>
            </div>
          </div>

          <div class="vl-form-col--12-12" v-if="municipalityFlow.overlapWarning">
            <vl-alert mod-warning mod-small style="padding: 0">
              <div style="margin: 1.5rem">
                De contour voor deze extractaanvraag overlapt met de contour van een andere, open extractaanvraag.
                <p>
                  <label class="vl-checkbox" for="municipality-overlap-warning">
                    <input
                      class="vl-checkbox__toggle"
                      type="checkbox"
                      id="municipality-overlap-warning"
                      v-model="municipalityFlow.overlapWarningAccepted"
                    />
                    <span class="vl-checkbox__label">
                      <i class="vl-checkbox__box" aria-hidden="true"></i>
                      Ik wens toch het extract aan te vragen
                    </span>
                  </label>
                </p>
              </div>
            </vl-alert>
          </div>

          <div class="vl-form-col--12-12">
            <vl-action-group>
              <vl-button @click="currentStep = steps.Step2_Municipality">Vorige</vl-button>
              <vl-button
                @click="submitMunicipalityRequest"
                :mod-disabled="
                  isSubmitting ||
                  !isDescriptionValid(municipalityFlow.description) ||
                  !municipalityFlowHasIsInformative ||
                  isCheckingOverlap ||
                  (municipalityFlow.overlapWarning && !municipalityFlow.overlapWarningAccepted)
                "
              >
                Extract aanvragen
              </vl-button>
            </vl-action-group>
          </div>
          <div class="vl-form-col--12-12">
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
          </div>
        </div>
      </div>

      <div v-show="currentStep == steps.Step2_Contour">
        <h3>Stap 2: Details van de contour</h3>
        <div class="vl-form-grid vl-form-grid--is-stacked">
          <!-- Eerst het datamodel: het bepaalt in welk coördinatensysteem de contour hieronder opgegeven wordt. -->
          <template v-if="canChooseNieuwDatamodel">
            <div class="vl-form-col--12-12">
              <p>Wenst u een extract op te halen met data in het oude of in het nieuwe datamodel?</p>
            </div>
            <div class="vl-form-col--12-12">
              <label>
                <input v-model="contourFlow.datamodel" type="radio" value="oud" />
                Maak een extract aan met data in het oude datamodel (vóór de data-inwinning)
              </label>
            </div>
            <div class="vl-form-col--12-12">
              <label>
                <input v-model="contourFlow.datamodel" type="radio" value="nieuw" />
                Maak een extract aan met data in het nieuwe datamodel (na de data-inwinning)
              </label>
            </div>
          </template>
          <div class="vl-form-col--12-12">
            <p>Geef een contour op waarvoor u het extract wenst op te halen. Dit kan op één van twee manieren:</p>
          </div>
          <div class="vl-form-col--12-12">
            <label>
              <input v-model="contourFlow.contourType" type="radio" value="shp" />
              Laad een contour op in shapefile formaat
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <label>
              <input v-model="contourFlow.contourType" type="radio" value="wkt" />
              Geef een contour op in WKT formaat
            </label>
          </div>
          <template v-if="contourFlow.contourType === 'shp'">
            <div class="vl-form-col--12-12">
              <p>
                <br />
                Laad een shapefile op voor een (multi)polygoon in coördinatensysteem {{ contourFlowCoordinateSystem }}.
              </p>
              <vl-upload
                ref="vlUpload"
                id="upload-component"
                name="upload-component"
                url="#"
                upload-drag-text="Selecteer de op te laden bestanden (.shp, .prj)"
                upload-label="Shapefile"
                :auto-process="false"
                :options="uploadOptions"
                :max-files-msg="`Je mag maximaal ${uploadOptions.maxFiles} bestanden opladen.`"
                :mod-disabled="isUploading"
                @upload-success="isUploading = false"
                @upload-complete="isUploading = false"
                @upload-canceled="isUploading = false"
                @upload-file-added="uploadFileAdded"
                @upload-file-added-manually="uploadFileAdded"
                @upload-removed-file="uploadFileRemoved"
              />
            </div>
          </template>
          <template v-if="contourFlow.contourType === 'wkt'">
            <div class="vl-form-col--12-12">
              <p>
                <br />
                Geef een contour op (in WKT formaat, coördinatensysteem {{ contourFlowCoordinateSystem }}) waarvoor u
                het extract wenst op te halen.
              </p>
              <textarea
                class="vl-textarea"
                id="contour-wkt"
                cols="200"
                rows="4"
                v-model="contourFlow.wkt"
                @input="contourFlowWktChanged"
                @paste="contourFlowWktChanged"
              ></textarea>
            </div>
          </template>

          <div class="vl-form-col--12-12">
            <vl-action-group>
              <vl-button @click="currentStep = steps.Step1">Vorige</vl-button>
              <vl-button
                @click="approveStep2()"
                :class="{ 'vl-button--disabled': !contourFlowHasValidInput || !contourFlowHasDatamodel }"
                :disabled="!contourFlowHasValidInput || !contourFlowHasDatamodel"
              >
                Volgende
              </vl-button>
            </vl-action-group>
          </div>

          <vl-column v-if="alertInfo.title">
            <vl-alert
              :title="alertInfo.title"
              :mod-success="alertInfo.success"
              :mod-warning="alertInfo.warning"
              :mod-error="alertInfo.error"
            >
              <p>{{ alertInfo.text }}</p>
            </vl-alert>
          </vl-column>
        </div>
      </div>

      <div v-show="currentStep == steps.Step3_Contour">
        <h3>Stap 3: Beschrijving van het extract</h3>
        <div class="vl-form-grid vl-form-grid--is-stacked">
          <div class="vl-form-col--12-12">
            <p>Wenst u een oplading uit te voeren voor deze extractaanvraag?</p>
          </div>
          <div class="vl-form-col--12-12">
            <label>
              <input
                v-model="contourFlow.isInformative"
                type="radio"
                :value="false"
                @input="contourFlowUserSelectedIsInformative(false)"
              />
              Ja, ik wens een oplading uit te voeren
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <label>
              <input
                v-model="contourFlow.isInformative"
                type="radio"
                :value="true"
                @input="contourFlowUserSelectedIsInformative(true)"
              />
              Nee, ik vraag een informatief extract aan
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <label for="contour-description" class="vl-form__label __field__label">
              Geef een beschrijving op van het extract.
            </label>
          </div>
          <div class="vl-form-col--12-12">
            <vl-textarea
              id="contour-description"
              cols="200"
              rows="4"
              v-model="contourFlow.description"
              mod-block
            ></vl-textarea>
            <div v-if="!isDescriptionValid(contourFlow.description)">
              <vl-alert mod-warning mod-small>
                Gelieve een beschrijving mee te geven van minimaal 5 en maximaal 250 karakters. Enkel letters, cijfers,
                spaties en de leestekens - _ . , ( ) ' / : zijn toegelaten, en de beschrijving mag niet beginnen met = +
                - of @.
              </vl-alert>
            </div>
          </div>

          <div class="vl-form-col--12-12" v-if="contourFlow.overlapWarning">
            <vl-alert mod-warning mod-small style="padding: 0">
              <div style="margin: 1.5rem">
                De contour voor deze extractaanvraag overlapt met de contour van een andere, open extractaanvraag.
                <p>
                  <label class="vl-checkbox" for="contour-overlap-warning">
                    <input
                      class="vl-checkbox__toggle"
                      type="checkbox"
                      id="contour-overlap-warning"
                      v-model="contourFlow.overlapWarningAccepted"
                    />
                    <span class="vl-checkbox__label">
                      <i class="vl-checkbox__box" aria-hidden="true"></i>
                      Ik wens toch het extract aan te vragen
                    </span>
                  </label>
                </p>
              </div>
            </vl-alert>
          </div>
          <div class="vl-form-col--12-12">
            <vl-action-group>
              <vl-button @click="currentStep = steps.Step2_Contour">Vorige</vl-button>
              <vl-button
                @click="submitContourRequest"
                :mod-disabled="
                  isSubmitting ||
                  !isDescriptionValid(contourFlow.description) ||
                  !contourFlowHasIsInformative ||
                  !contourFlowHasDatamodel ||
                  isCheckingOverlap ||
                  (contourFlow.overlapWarning && !contourFlow.overlapWarningAccepted)
                "
                :mod-loading="isSubmitting"
              >
                Extract aanvragen
              </vl-button>
            </vl-action-group>
          </div>

          <div class="vl-form-col--8-12"></div>
          <div class="vl-form-col--6-12">
            <vl-alert v-if="contourFlow.hasGenericError" mod-error mod-small>
              <p>Er is een onverwachte fout opgetreden.</p>
            </vl-alert>
            <vl-alert v-if="contourFlow.validationErrors.length" mod-error title="Validatie fouten" mod-small>
              <ul>
                <li v-for="validationError in contourFlow.validationErrors" :key="validationError.code">
                  {{ validationError.reason }}
                </li>
              </ul>
            </vl-alert>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<script lang="ts">
import { PublicApi } from "../../../services";
import ValidationUtils from "@/core/utils/validation-utils";
import Municipalities from "../../../types/municipalities";
import RoadRegistry from "../../../types/road-registry";
import RoadRegistryExceptions from "../../../types/road-registry-exceptions";
import { featureToggles, WR_ENV } from "@/environment";

import { defineComponent } from "vue";
import { debounce } from "lodash";

enum WizardSteps {
  Step1 = 1,
  Step2_Municipality,
  Step2_Contour,
  Step3_Municipality,
  Step3_Contour,
}

export default defineComponent({
  data() {
    const contourTypes = ["shp", "wkt"];

    return {
      steps: WizardSteps,
      currentStep: WizardSteps.Step1,
      municipalities: [] as Municipalities.Gemeenten[],
      municipalityFlow: {
        nisCode: "",
        description: "",
        validationErrors: [] as RoadRegistry.ValidationError[],
        hasGenericError: false,
        isInformative: null as boolean | null,
        overlapWarning: false,
        overlapWarningAccepted: false,
      },
      contourFlow: {
        contourTypes,
        contourType: contourTypes[0],
        wkt: "",
        wktIsValid: false,
        wktIsLargerThanMaximumArea: false,
        area: 0,
        areaMaximumSquareKilometers: 0,
        files: [] as Array<File>,
        description: "",
        validationErrors: [] as RoadRegistry.ValidationError[],
        hasGenericError: false,
        isInformative: null as boolean | null,
        // Leeg tot de gebruiker kiest: bij een eigen contour valt het datamodel niet af te leiden.
        datamodel: null as "oud" | "nieuw" | null,
        overlapWarning: false,
        overlapWarningAccepted: false,
      },
      validation: {
        description: {
          minLength: 5,
          maxLength: 250,
        },
      },
      isCheckingOverlap: false as boolean,
      isCheckingWkt: false as boolean,
      isUploading: false as boolean,
      isSubmitting: false as boolean,
      debouncedCheckIfContourWktIsValid: () => {},
    };
  },
  computed: {
    uploadOptions() {
      return {
        uploadMultiple: true,
        autoQueue: false,
        autoProcessQueue: false,
        maxFiles: 2,
        maxFilesize: 28672000, //28MB,
        acceptedFiles: ".shp, .prj",
        paramName: "archive",
        headers: {},
      };
    },
    hasAllRequiredUploadFiles(): boolean {
      const requiredFileExtensions = [".shp", ".prj"];

      let fileNameWithoutExt = "";

      const files = this.contourFlow.files as Array<File>;

      if (files.length !== requiredFileExtensions.length) {
        return false;
      }

      return (
        requiredFileExtensions.filter((ext) => {
          let file = files.find((file) => file.name.toLowerCase().endsWith(ext));
          if (!file) {
            return false;
          }

          let name = file.name.substring(0, file.name.length - ext.length);
          if (!fileNameWithoutExt) {
            fileNameWithoutExt = name;
            return true;
          }

          return name === fileNameWithoutExt;
        }).length === requiredFileExtensions.length
      );
    },
    contourFlowFilesAreWithSizeLimit(): boolean {
      let totalFileBytes = this.contourFlow.files.map((x) => x.size).reduce((sum, x) => sum + x, 0);
      return totalFileBytes <= 9000000; // max limit for public-api is 10MB
    },
    municipalityFlowHasIsInformative(): boolean {
      return this.municipalityFlow.isInformative !== null;
    },
    contourFlowHasIsInformative(): boolean {
      return this.contourFlow.isInformative !== null;
    },
    // Staat de toggle uit, dan krijgt elk extract het oude datamodel en valt er niets te kiezen.
    canChooseNieuwDatamodel(): boolean {
      return featureToggles.useDomainV2BijhoudingExtract;
    },
    contourFlowHasDatamodel(): boolean {
      return !this.canChooseNieuwDatamodel || this.contourFlow.datamodel !== null;
    },
    // Het oude datamodel werkt in Lambert 1972, het nieuwe uitsluitend in Lambert 2008.
    contourFlowCoordinateSystem(): string {
      return this.canChooseNieuwDatamodel && this.contourFlow.datamodel === "nieuw" ? "Lambert 2008" : "Lambert 1972";
    },
    contourFlowHasValidInput(): boolean {
      switch (this.contourFlow.contourType) {
        case "wkt":
          return !!this.contourFlow.wkt && this.contourFlow.wktIsValid && !this.contourFlow.wktIsLargerThanMaximumArea;
        case "shp":
          return this.hasAllRequiredUploadFiles && this.contourFlowFilesAreWithSizeLimit;
      }

      throw new Error(`Not implemented contour type: ${this.contourFlow.contourType}`);
    },
    alertInfo(): { success: boolean; warning: boolean; error: boolean; title: string; text: string } {
      const status = {
        success: false,
        warning: false,
        error: false,
        title: "",
        text: "",
      };

      if (this.contourFlow.contourType === "wkt" && this.contourFlow.wkt && !this.isCheckingWkt) {
        if (!this.contourFlow.wktIsValid) {
          status.title = "Ongeldige contour";
          status.text =
            "Gelieve als contour een multipolygoon in WKT-formaat mee te geven die de OGC standaard respecteert.";
          status.error = true;
          return status;
        }

        if (this.contourFlow.wktIsLargerThanMaximumArea) {
          status.title = "Ongeldige contour";
          status.text =
            "Gelieve als contour een maximum van " +
            this.contourFlow.areaMaximumSquareKilometers +
            " km² aan te houden.";
          status.error = true;
          return status;
        }
      }

      if (this.contourFlow.contourType === "shp" && this.contourFlow.files.length > 0) {
        if (!this.hasAllRequiredUploadFiles) {
          status.title = "Ongeldige contour";
          status.text =
            "Gelieve precies één .shp bestand en één .prj bestand op te laden. Beide bestanden moeten dezelfde bestandsnaam hebben.";
          status.error = true;
          return status;
        }

        if (!this.contourFlowFilesAreWithSizeLimit) {
          status.title = "Ongeldige contour";
          status.text = "De geselecteerde bestanden zijn te groot. De maximale grootte is 9 MB.";
          status.error = true;
          return status;
        }
      }

      return status;
    },
  },
  watch: {
    currentStep() {
      switch (this.currentStep) {
        case this.steps.Step3_Municipality:
          this.municipalityFlow.validationErrors = [];
          this.municipalityFlow.hasGenericError = false;
          break;
        case this.steps.Step3_Contour:
          this.contourFlow.validationErrors = [];
          this.contourFlow.hasGenericError = false;
          break;
      }
    },
  },
  created() {
    this.debouncedCheckIfContourWktIsValid = debounce(this.checkIfContourWktIsValid, 500, { trailing: true });
  },
  async mounted() {
    await this.loadMunicipalities();
  },
  methods: {
    async loadMunicipalities() {
      let municipalities = [] as Municipalities.Gemeenten[];
      try {
        municipalities = await PublicApi.Municipalities.getAll();
      } catch (err) {
        if (WR_ENV === "development") {
          municipalities = [];
        } else {
          throw err;
        }
      }

      if (municipalities.length === 0) {
        municipalities = [
          {
            identificator: { id: "", naamruimte: "", objectId: "11001", versieId: "" },
            detail: "",
            gemeentenaam: {
              geografischeNaam: {
                spelling: "11001 (failed to load municipalities)",
                taal: Municipalities.Taal.Nl,
              },
            },
            gemeenteStatus: Municipalities.GemeenteStatus.InGebruik,
          },
        ];
      }

      this.municipalities = municipalities.sort((m1, m2) => {
        if (m1.gemeentenaam.geografischeNaam.spelling > m2.gemeentenaam.geografischeNaam.spelling) {
          return 1;
        }
        if (m1.gemeentenaam.geografischeNaam.spelling < m2.gemeentenaam.geografischeNaam.spelling) {
          return -1;
        }
        return 0;
      });
    },
    async approveStep2() {
      await this.checkIfContourWktIsValid();
      if (!this.contourFlowHasValidInput) {
        return;
      }

      this.currentStep = this.steps.Step3_Contour;
    },
    contourTypeChanged(value: string) {
      this.contourFlow.contourType = value;
    },
    async municipalityFlowUserSelectedIsInformative(isInformative: boolean) {
      if (!featureToggles.useOverlapCheck) {
        return;
      }

      if (isInformative) {
        this.municipalityFlow.overlapWarning = false;
        this.municipalityFlow.overlapWarningAccepted = false;
        return;
      }

      if (this.municipalityFlow.overlapWarning) {
        return;
      }

      this.isCheckingOverlap = true;

      try {
        let response = await PublicApi.Extracts.V2.getOverlappingExtractsByNisCode(this.municipalityFlow.nisCode);
        this.municipalityFlow.overlapWarning = !this.municipalityFlow.isInformative && response.downloadIds.length > 0;
      } finally {
        this.isCheckingOverlap = false;
      }
    },
    async submitMunicipalityRequest() {
      this.isSubmitting = true;
      try {
        this.municipalityFlow.validationErrors = [];
        this.municipalityFlow.hasGenericError = false;

        if (!this.municipalityFlowHasIsInformative) {
          return;
        }

        const requestData: RoadRegistry.ExtractDownloadaanvraagPerNisCodeBody = {
          nisCode: this.municipalityFlow.nisCode,
          beschrijving: this.municipalityFlow.description,
          informatief: this.municipalityFlow.isInformative as boolean,
        };

        // De inwinningsstatus van de gemeente bepaalt het datamodel: is ze ingewonnen, dan hoort het extract in het
        // hernieuwde datamodel thuis. Zolang de inwinning niet gestart of bezig is, blijft het het oude.
        const useNieuwDatamodel =
          this.canChooseNieuwDatamodel &&
          (await PublicApi.Inwinningsstatus.getGemeente(this.municipalityFlow.nisCode)).inwinningsstatus === "compleet";

        let downloadExtractResponse = useNieuwDatamodel
          ? await PublicApi.Extracts.V3.requestExtractByNisCode(requestData)
          : await PublicApi.Extracts.V2.requestExtractByNisCode(requestData);

        this.$router.push({ name: "extractDetailsV2", params: { downloadId: downloadExtractResponse.downloadId } });
      } catch (exception) {
        if (exception instanceof RoadRegistryExceptions.BadRequestError) {
          this.municipalityFlow.validationErrors = ValidationUtils.convertValidationErrorsToArray(
            exception.error.validationErrors
          );
        } else {
          console.error("Submit municipality failed", exception);
          this.municipalityFlow.hasGenericError = true;
        }
      } finally {
        this.isSubmitting = false;
      }
    },

    async submitContourRequest() {
      this.isSubmitting = true;
      try {
        this.contourFlow.validationErrors = [];
        this.contourFlow.hasGenericError = false;

        if (!this.contourFlowHasIsInformative) {
          return;
        }

        if (!this.contourFlowHasDatamodel) {
          return;
        }

        let downloadExtractResponse: RoadRegistry.RequestExtractResponse;

        // Bij een eigen contour valt niet af te leiden welk datamodel de gebruiker wil: de contour kan over ingewonnen
        // en niet-ingewonnen gebied heen liggen. Daarom is het een expliciete keuze.
        const extracts =
          this.canChooseNieuwDatamodel && this.contourFlow.datamodel === "nieuw"
            ? PublicApi.Extracts.V3
            : PublicApi.Extracts.V2;

        switch (this.contourFlow.contourType) {
          case "shp":
            {
              const requestData: RoadRegistry.ExtractDownloadaanvraagPerBestandBody = {
                bestanden: this.contourFlow.files,
                beschrijving: this.contourFlow.description,
                informatief: this.contourFlow.isInformative as boolean,
              };
              downloadExtractResponse = await extracts.requestExtractByFile(requestData);
            }
            break;
          case "wkt":
            {
              const requestData: RoadRegistry.ExtractDownloadaanvraagPerContourBody = {
                contour: this.contourFlow.wkt,
                beschrijving: this.contourFlow.description,
                informatief: this.contourFlow.isInformative as boolean,
              };

              downloadExtractResponse = await extracts.requestExtractByContour(requestData);
            }
            break;
          default:
            throw new Error(`Not implemented contour type: ${this.contourFlow.contourType}`);
        }

        this.$router.push({ name: "extractDetailsV2", params: { downloadId: downloadExtractResponse.downloadId } });
      } catch (exception) {
        if (exception instanceof RoadRegistryExceptions.BadRequestError) {
          this.contourFlow.validationErrors = ValidationUtils.convertValidationErrorsToArray(
            exception.error.validationErrors
          );
        } else {
          console.error("Submit contour failed", exception);
          this.contourFlow.hasGenericError = true;
        }
      } finally {
        this.isSubmitting = false;
      }
    },

    isDescriptionValid(description: string): boolean {
      const validationRules = this.validation.description;

      if (!description) return false;
      if (description.length < validationRules.minLength) return false;
      if (description.length > validationRules.maxLength) return false;
      if (!ValidationUtils.isSafeFreeText(description)) return false;

      return true;
    },

    uploadFileAdded(file: File) {
      this.contourFlow.files.push(file);
    },
    uploadFileRemoved(file: File) {
      let index = this.contourFlow.files.indexOf(file);
      this.contourFlow.files.splice(index, 1);
    },
    async contourFlowWktChanged() {
      this.resetContourFlow();
      this.isCheckingWkt = true;
      this.debouncedCheckIfContourWktIsValid();
    },
    async contourFlowUserSelectedIsInformative(isInformative: boolean) {
      if (!featureToggles.useOverlapCheck) {
        return;
      }

      if (isInformative || this.contourFlow.contourType !== "wkt") {
        this.contourFlow.overlapWarning = false;
        this.contourFlow.overlapWarningAccepted = false;
        return;
      }

      if (this.contourFlow.overlapWarning) {
        return;
      }

      this.isCheckingOverlap = true;
      try {
        let response = await PublicApi.Extracts.V2.getOverlappingExtractsByContour(this.contourFlow.wkt);
        this.contourFlow.overlapWarning = !this.contourFlow.isInformative && response.downloadIds.length > 0;
      } finally {
        this.isCheckingOverlap = false;
      }
    },
    resetContourFlow() {
      this.contourFlow.wktIsValid = false;
      this.contourFlow.wktIsLargerThanMaximumArea = false;
      this.contourFlow.area = 0;
      this.contourFlow.areaMaximumSquareKilometers = 0;
      this.contourFlow.overlapWarning = false;
      this.contourFlow.overlapWarningAccepted = false;
    },
    async checkIfContourWktIsValid(): Promise<RoadRegistry.ValidateWktResponse | void> {
      if (!this.contourFlow.wkt) {
        return;
      }

      this.resetContourFlow();
      this.isCheckingWkt = true;

      try {
        let response = await PublicApi.Information.postValidateWkt(this.contourFlow.wkt);
        this.contourFlow.wktIsValid = response.isValid;
        this.contourFlow.wktIsLargerThanMaximumArea = response.isLargerThanMaximumArea;
        this.contourFlow.area = response.area;
        this.contourFlow.areaMaximumSquareKilometers = response.areaMaximumSquareKilometers;
      } catch (err) {
        console.error("WKT is invalid", err);
        this.contourFlow.wktIsValid = false;
        this.contourFlow.wktIsLargerThanMaximumArea = false;
        this.contourFlow.area = 0;
        this.contourFlow.areaMaximumSquareKilometers = 0;
      } finally {
        this.isCheckingWkt = false;
      }
    },
  },
});
</script>
