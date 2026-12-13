export type Speltak = "bevers" | "welpen" | "scouts" | "explorers" | "roverscouts" | "plusscouts";
export type Relationship = "ouder" | "voogd" | "anders";

export interface RegistrationGuardian {
    name: string;
    relationship: Relationship;
    phone: string;
    email: string;
}

// A second guardian can be included with just a name and a phone number or email.
type OptionalGuardian = { name: string } & Partial<Omit<RegistrationGuardian, "name">>;

type Payment =
    | { directDebit: true; iban: string; accountHolder: string }
    | { directDebit: false; iban?: never; accountHolder?: never };

export type RegistrationDetails = {
    registrationDate: string;
    section: Speltak;
    firstName: string;
    initials: string;
    lastName: string;
    dateOfBirth?: string;
    address: string;
    postalCode: string;
    city: string;
    guardian1: RegistrationGuardian;
    guardian2?: OptionalGuardian;
    photoConsent: boolean;
    declaration: { name: string; date: string; place: string; agreed: true };
} & Payment;

export type RegistrationRequest = RegistrationDetails & {
    source: "association";
    turnstileToken: string;
};
