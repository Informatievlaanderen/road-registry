import RoadRegistry from "@/types/road-registry";

const ValidationUtils = {
  convertValidationErrorsToFileProblems: (validationErrors: any) => {
    return Object.keys(validationErrors).map((key: string) => {
      return {
        file: key,
        problems: validationErrors[key].map((validationError: any) => ({
          severity: "Error",
          text: validationError.reason,
        })),
      };
    });
  },

  convertValidationErrorsToArray: (validationErrors: any): RoadRegistry.ValidationError[] => {
    return Object.keys(validationErrors).flatMap((key: string) => {
      return validationErrors[key].map((validationError: any) => ({
        code: key,
        reason: validationError.reason,
      }));
    });
  },

  // The same rule the API holds the description of a new extract to: letters, digits, spaces and a few punctuation
  // marks, so no markup or encoded forms of it. An accent on its own is allowed only right after the letter it
  // belongs to.
  hasOnlySafeTextCharacters: (value: string): boolean => {
    return /^(?:\p{L}\p{Mn}*|[\p{Nd} \-_.,()'/:])*$/u.test(value);
  },

  // A spreadsheet reads a value that starts with = + - or @ as a formula, and the description ends up in the dbase
  // files of the extract.
  isSafeFreeText: (value: string): boolean => {
    if (!value?.trim()) return false;

    return ValidationUtils.hasOnlySafeTextCharacters(value) && !/^[=+\-@]/.test(value.trimStart());
  },
};

export default ValidationUtils;
