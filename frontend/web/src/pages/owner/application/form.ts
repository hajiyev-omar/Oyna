import type {
  PartnerApplication,
  PartnerField,
  PartnerForm,
} from "@/shared/api/types";

export const steps = ["company", "documents", "complex", "contract"] as const;
export const documentKinds = ["Registration", "DirectorId", "Lease"] as const;

export interface FormProps {
  form: PartnerForm;
  change: (values: Partial<PartnerForm>) => void;
}

const emptyForm: PartnerForm = {
  companyName: null,
  voen: null,
  directorName: null,
  complexName: null,
  address: null,
  district: null,
  latitude: null,
  longitude: null,
  amenities: [],
  opensAt: "08:00",
  closesAt: "24:00",
  fields: [],
};

export function getForm(application: PartnerApplication | null): PartnerForm {
  if (!application) return emptyForm;
  const { form } = application;
  // The server takes both hours or none.
  return form.opensAt && form.closesAt
    ? form
    : { ...form, opensAt: emptyForm.opensAt, closesAt: emptyForm.closesAt };
}

export function newField(name: string): PartnerField {
  return {
    name,
    format: "5x5",
    surface: "ArtificialGrass",
    indoor: false,
    lengthMeters: null,
    widthMeters: null,
    pricePerHourMinor: null,
  };
}

// The green marks of the steps. The server checks everything again.
export function isStepDone(
  step: number,
  form: PartnerForm,
  application: PartnerApplication | null,
) {
  if (step === 0) return !!(form.companyName && form.voen && form.directorName);
  if (step === 1) return application?.documents.length === documentKinds.length;
  if (step === 2)
    return !!(
      form.complexName &&
      form.address &&
      form.district &&
      form.latitude &&
      form.fields?.length &&
      application?.photos.length
    );
  return false;
}
