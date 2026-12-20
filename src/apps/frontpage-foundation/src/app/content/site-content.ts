/**
 * All Dutch copy and building facts for the website.
 *
 * Everything marked "TODO: verify" is placeholder data and has to be replaced
 * with the real numbers, rates and rules before the site goes live.
 */

import type { LockId } from '../lock-access/lock-access-request';
import type { IconName } from '../shared/icon/icon';

export interface PhotoSlot {
  /** Path below `public/`, without size suffix or extension (e.g. `images/groot-gebouw`). `null` renders a placeholder. */
  readonly src: string | null;
  readonly alt: string;
}

/** Text with an optional shorter variant that phones show instead. */
export interface Copy {
  readonly long: string;
  readonly short?: string;
}

export interface NavItem {
  readonly path: string;
  readonly label: string;
}

export interface TitledText {
  readonly title: string;
  readonly text: string;
}

export interface FaqItem {
  readonly question: string;
  readonly answer: Copy;
}

/** A line with an icon, a bold lead-in and the rest of the sentence. */
export interface Feature {
  readonly icon: IconName;
  readonly strong: string;
  readonly rest: string;
}

export interface GalleryPhoto {
  readonly src: string;
  readonly alt: string;
  readonly title: string;
  readonly text: string;
  /** Used in the "Vergroot foto: …" button label. */
  readonly label: string;
  /** CSS aspect-ratio. */
  readonly ratio: string;
  /** Number of grid columns the photo spans on desktop. */
  readonly span?: number;
}

export interface BuildingInfo {
  readonly id: 'groot' | 'klein';
  readonly eyebrow: string;
  readonly name: string;
  readonly summary: string;
  readonly photo: PhotoSlot;
  readonly features: readonly Feature[];
  readonly gallery: readonly GalleryPhoto[];
}

export const foundation = {
  name: 'Stichting Blokhut De Wildert',
  address: {
    street: 'Huijbergsebaan 415',
    postalCode: '4624 RG',
    city: 'Bergen op Zoom',
  },
  /** Google Workspace domains that may sign in to the management area. */
  workspaceDomains: ['scpp.nl', 'blokhutdewildert.nl'],
  mapsUrl:
    'https://www.google.com/maps/place/Huijbergsebaan+415,+4624+RG+Bergen+op+Zoom/@51.4749186,4.3217393,17z/data=!3m1!4b1!4m6!3m5!1s0x47c412df2792939d:0x2488ef6c5c301ba5!8m2!3d51.4749186!4d4.3243142!16s%2Fg%2F11b8v55kgp?entry=ttu&g_ep=EgoyMDI2MTAyNy4wIKXMDSoASAFQAw%3D%3D',
} as const;

/** "@scpp.nl of @blokhutdewildert.nl", for copy about which accounts may sign in. */
export const workspaceDomainsText = foundation.workspaceDomains
  .map((domain) => `@${domain}`)
  .join(' of ');

export const navItems: readonly NavItem[] = [
  { path: '/', label: 'Home' },
  { path: '/gebouw', label: 'Gebouwen & foto’s' },
  { path: '/ligging', label: 'Ligging' },
  { path: '/tarieven', label: 'Tarieven & info' },
  { path: '/contact', label: 'Contact' },
];

// TODO: verify
export const building = {
  capacity: 45,
  earliestStart: '08:00',
  latestEnd: '22:00',
} as const;

/* ---------------------------------------------------------------------------
 * Prices. Every price on the site is read from here, so a change is one edit.
 * ------------------------------------------------------------------------- */

export interface RentalOption {
  readonly id: 'groot' | 'klein' | 'beide';
  readonly label: string;
  /** Label for tight spaces such as the price cards on phones. */
  readonly shortLabel: string;
  /** Euros per day, flat, for non-commercial renters. */
  readonly amount: number;
  readonly description: string;
  readonly photo: PhotoSlot;
}

// TODO: verify
export const rentalOptions = [
  {
    id: 'groot',
    label: 'Groot gebouw',
    shortLabel: 'Groot gebouw',
    amount: 100,
    description: 'Twee activiteitenruimtes, keuken en toiletten.',
    photo: { src: 'images/groot-gebouw', alt: 'Het grote gebouw van buiten' },
  },
  {
    id: 'klein',
    label: 'Klein gebouw',
    shortLabel: 'Klein gebouw',
    amount: 75,
    description: 'Eén activiteitenruimte, keuken, toiletten en washok.',
    photo: { src: 'images/klein-gebouw', alt: 'Het kleine gebouw van buiten' },
  },
  {
    id: 'beide',
    label: 'Beide gebouwen',
    shortLabel: 'Beide gebouwen',
    amount: 150,
    description: 'Het hele clubhuis, voor groepen tot 45 personen.',
    photo: {
      src: 'images/terrein-gebouwen',
      alt: 'De twee gebouwen van het clubhuis tussen de herfstbomen',
    },
  },
] as const satisfies readonly RentalOption[];

/** What a renter can choose. */
export type BuildingChoice = (typeof rentalOptions)[number]['id'];

/** The surcharge for commercial renters (schools and companies), as a fraction of the day rate. */
export const commercialSurcharge = 0.5;

/**
 * Every building a stored reservation can hold. `terrein` (the outdoor area on its own) can no longer be rented, but
 * reservations made earlier may still say it; management keeps showing and editing them.
 */
export const buildingLabels = {
  groot: 'Groot gebouw',
  klein: 'Klein gebouw',
  beide: 'Beide gebouwen',
  terrein: 'Alleen het buitenterrein',
} as const satisfies Record<string, string>;

export type StoredBuilding = keyof typeof buildingLabels;

/** Free cancellation up to this many weeks before the rental day. */
export const freeCancellationWeeks = 4;

export interface Daypart {
  readonly id: 'ochtend' | 'middag' | 'avond';
  readonly label: string;
  /** 24-hour time (HH:mm). */
  readonly from: string;
  /** 24-hour time (HH:mm). */
  readonly to: string;
}

/** The rental is priced per day. The dagdelen show when the renter is there; consecutive ones join up without a gap. */
// TODO: verify
export const dayparts = [
  { id: 'ochtend', label: 'Ochtend', from: '08:00', to: '12:00' },
  { id: 'middag', label: 'Middag', from: '12:00', to: '17:00' },
  { id: 'avond', label: 'Avond', from: '17:00', to: '22:00' },
] as const satisfies readonly Daypart[];

export type DaypartId = (typeof dayparts)[number]['id'];

/**
 * `€ 100`, or `€ 100,00` with `cents`. An amount with cents always shows them (`€ 112,50`).
 * Amounts stay below 1.000, so no thousands separator.
 */
export function formatEuro(amount: number, cents = false): string {
  const exact = Number.isInteger(amount);
  return `€ ${cents || !exact ? amount.toFixed(2).replace('.', ',') : amount}`;
}

export function rentalOption(id: BuildingChoice): RentalOption {
  return rentalOptions.find((option) => option.id === id) as RentalOption;
}

export function lowestRate(): number {
  return Math.min(...rentalOptions.map((option) => option.amount));
}

/** `50`, the surcharge as a percentage. */
export const commercialPercentage = Math.round(commercialSurcharge * 100);

/** What a commercial renter pays per day for a rate of `amount` euros. */
export function commercialRate(amount: number): number {
  return amount + amount * commercialSurcharge;
}

/** The commercial day rates in a sentence, for the rates page. */
const commercialPrices = {
  long: `${formatEuro(commercialRate(rentalOption('groot').amount))} per dag voor het grote gebouw, ${formatEuro(commercialRate(rentalOption('klein').amount))} voor het kleine gebouw en ${formatEuro(commercialRate(rentalOption('beide').amount))} voor beide gebouwen`,
  short: [...rentalOptions]
    .map((option) => formatEuro(commercialRate(option.amount)))
    .join(' / ')
    .concat(' per dag'),
};

/* ---------------------------------------------------------------------------
 * Pages
 * ------------------------------------------------------------------------- */

export interface Fact {
  readonly icon: IconName;
  readonly title: Copy;
  readonly text: string;
}

export interface Audience {
  readonly icon: IconName;
  readonly title: string;
  readonly text: Copy;
}

export interface BuildingCard {
  readonly id: 'groot' | 'klein';
  readonly name: string;
  readonly photo: PhotoSlot;
  readonly text: string;
  readonly pills: readonly string[];
  readonly linkLabel: string;
}

export const facilities: readonly Copy[] = [
  { long: 'Verwarming' },
  { long: 'Gas, water en elektra (normaal gebruik)', short: 'Gas, water en elektra' },
  { long: 'Gratis wifi' },
  { long: 'Kampvuurplek' },
  { long: 'Parkeerplaats op het terrein', short: 'Parkeerplaats' },
];

export const home = {
  eyebrow: <Copy>{
    long: 'Bergen op Zoom · te huur voor dagactiviteiten',
    short: 'Bergen op Zoom · dagverhuur',
  },
  heroTitle: 'Huur ons clubhuis in Bergen op Zoom',
  heroText: <Copy>{
    long: 'Twee gebouwen met een eigen keuken, een ruim buitenterrein in het bos en de A4 en A58 om de hoek. Voor familiedagen, schooldagen, bedrijfsuitjes en workshops.',
    short:
      'Twee gebouwen met een eigen keuken, een ruim terrein in het bos en de A4 en A58 om de hoek.',
  },
  heroPhoto: <PhotoSlot>{
    src: 'images/terrein-gebouwen',
    alt: 'De twee gebouwen van het clubhuis tussen de herfstbomen',
  },
  facts: <readonly Fact[]>[
    {
      icon: 'users',
      title: { long: `Tot ${building.capacity} personen` },
      text: 'over twee gebouwen',
    },
    {
      icon: 'clock',
      title: {
        long: `${building.earliestStart} – ${building.latestEnd} uur`,
        short: `${building.earliestStart} – ${building.latestEnd}`,
      },
      text: 'alleen overdag',
    },
    {
      icon: 'tag',
      title: { long: `Vanaf ${formatEuro(lowestRate())}` },
      text: 'per dag',
    },
    {
      icon: 'map-pin',
      title: { long: 'Bij de A4 en A58', short: 'Bij A4 en A58' },
      text: 'parkeren op het terrein',
    },
  ],
  intro: {
    title: 'Welkom bij De Wildert',
    paragraphs: <readonly Copy[]>[
      {
        long: 'Stichting Blokhut De Wildert beheert en verhuurt het clubhuis aan de Huijbergsebaan in Bergen op Zoom. De gebouwen zijn ingericht op groepen: er is ruimte om te koken, te eten, samen te werken en buiten te spelen.',
      },
      {
        long: 'De opbrengst van de verhuur gaat naar het onderhoud van de gebouwen en het terrein, zodat het een fijne plek blijft voor jong en oud.',
        short:
          'De opbrengst van de verhuur gaat naar het onderhoud van de gebouwen en het terrein.',
      },
    ],
    linkLabel: 'Bekijk alle gebouwen en foto’s →',
    /** One tall photo on the left, two stacked on the right. */
    mosaic: <readonly PhotoSlot[]>[
      {
        src: 'images/groot-gebouw-grote-ruimte',
        alt: 'De grote activiteitenruimte in het grote gebouw',
      },
      {
        src: 'images/klein-gebouw-ruimte-1',
        alt: 'De activiteitenruimte in het kleine gebouw',
      },
      { src: 'images/groot-gebouw-keuken', alt: 'De keuken in het grote gebouw' },
    ],
  },
  buildings: {
    title: 'Twee gebouwen, één terrein',
    intro: <Copy>{
      long: 'Huur het gebouw dat bij uw groep past, of allebei. Elk gebouw heeft een eigen keuken en toiletten.',
      short: 'Huur het gebouw dat bij uw groep past, of allebei.',
    },
    cards: <readonly BuildingCard[]>[
      {
        id: 'groot',
        name: 'Groot gebouw',
        photo: { src: 'images/groot-gebouw', alt: 'Het grote gebouw van buiten' },
        text: 'Twee activiteitenruimtes (een grote en een kleine), een keuken en twee toiletten. Geschikt voor workshops, trainingen, feesten en bijeenkomsten.',
        pills: ['2 activiteitenruimtes', 'Eigen keuken', '2 toiletten'],
        linkLabel: 'Bekijk het grote gebouw →',
      },
      {
        id: 'klein',
        name: 'Klein gebouw',
        photo: { src: 'images/klein-gebouw', alt: 'Het kleine gebouw van buiten' },
        text: 'Eén activiteitenruimte, een keuken en twee toiletten, plus een washok. Ideaal voor een kleiner gezelschap.',
        pills: ['1 activiteitenruimte', 'Eigen keuken', 'Washok'],
        linkLabel: 'Bekijk het kleine gebouw →',
      },
    ],
  },
  audiencesTitle: 'Voor wie?',
  audiencesIntro: <Copy>{
    long: `Voor dagactiviteiten met groepen tot ${building.capacity} personen.`,
    short: `Dagactiviteiten met groepen tot ${building.capacity} personen.`,
  },
  audiences: <readonly Audience[]>[
    {
      icon: 'heart',
      title: 'Gezinnen en families',
      text: {
        long: 'Voor een familiedag, een kinderfeestje of een verjaardag.',
        short: 'Familiedag, kinderfeestje of verjaardag.',
      },
    },
    {
      icon: 'book',
      title: 'Scholen',
      text: {
        long: 'Voor een projectdag, een schooldag buiten de deur of een ouderavond.',
        short: 'Projectdag, schooldag buiten de deur of ouderavond.',
      },
    },
    {
      icon: 'briefcase',
      title: 'Bedrijven',
      text: {
        long: 'Voor een bedrijfsuitje, een training, een werkoverleg of een teamdag.',
        short: 'Bedrijfsuitje, training, werkoverleg of teamdag.',
      },
    },
  ],
  location: {
    title: 'Midden in het bos, vlak bij de snelweg',
    text: <Copy>{
      long: 'Het clubhuis ligt extreem dicht bij de op- en afritten van de A4 en de A58 en is daardoor snel te bereiken. Parkeren kan op het terrein.',
      short: 'Dicht bij de op- en afritten van de A4 en de A58. Parkeren kan op het terrein.',
    },
    routeLabel: 'Route plannen',
    facilitiesTitle: 'Aanwezig',
  },
};

export const buildingPage = {
  title: 'Gebouwen & foto’s',
  lead: 'Een groot en een klein gebouw, elk met een eigen keuken en twee toiletten.',
  buildings: <readonly BuildingInfo[]>[
    {
      id: 'groot',
      eyebrow: 'Gebouw 1',
      name: 'Groot gebouw',
      summary:
        'Het grootste deel van het clubhuis, met een ruime zaal voor de hele groep en een aparte kleinere ruimte.',
      photo: { src: 'images/groot-gebouw', alt: 'Het grote gebouw van buiten' },
      features: [
        { icon: 'room', strong: '2 activiteitenruimtes', rest: ', een grote en een kleine' },
        { icon: 'kitchen', strong: 'Eigen keuken', rest: ', zonder kookgerei en servies' },
        { icon: 'toilet', strong: '2 toiletten', rest: '' },
      ],
      gallery: [
        {
          src: 'images/groot-gebouw-grote-ruimte',
          alt: 'De grote activiteitenruimte met tafels en stoelen',
          title: 'Grote activiteitenruimte',
          text: 'Ruime zaal met tafels en stoelen. Voor workshops, trainingen, feesten en bijeenkomsten.',
          label: 'grote activiteitenruimte',
          ratio: '16 / 9',
          span: 2,
        },
        {
          src: 'images/groot-gebouw-keuken',
          alt: 'De keuken in het grote gebouw',
          title: 'Keuken',
          text: 'Eigen keuken in het grote gebouw.',
          label: 'keuken',
          ratio: '4 / 5',
        },
      ],
    },
    {
      id: 'klein',
      eyebrow: 'Gebouw 2',
      name: 'Klein gebouw',
      summary: 'Eén ruimte voor een kleiner gezelschap, of als tweede plek naast het grote gebouw.',
      photo: { src: 'images/klein-gebouw', alt: 'Het kleine gebouw van buiten' },
      features: [
        { icon: 'room', strong: '1 activiteitenruimte', rest: ' met biertafels en banken' },
        { icon: 'kitchen', strong: 'Eigen keuken', rest: ', zonder kookgerei en servies' },
        { icon: 'drop', strong: 'Washok', rest: ' met lange wasbak · 2 toiletten' },
      ],
      gallery: [
        {
          src: 'images/klein-gebouw-ruimte-1',
          alt: 'De activiteitenruimte in het kleine gebouw',
          title: 'Activiteitenruimte',
          text: 'Tafels en stoelen voor activiteiten.',
          label: 'activiteitenruimte',
          ratio: '4 / 3',
        },
        {
          src: 'images/klein-gebouw-ruimte-2',
          alt: 'Dezelfde ruimte vanaf de andere kant, met biertafels en banken',
          title: 'Andere kant',
          text: 'Genoeg vrije vloer voor spel.',
          label: 'andere kant van de ruimte',
          ratio: '4 / 3',
        },
        {
          src: 'images/klein-gebouw-washok',
          alt: 'Het washok met een lange wasbak',
          title: 'Washok',
          text: 'Lange wasbak met meerdere kranen.',
          label: 'washok',
          ratio: '4 / 3',
        },
      ],
    },
  ],
  cta: {
    title: 'Liever eerst zelf kijken?',
    text: 'Maak een afspraak om het clubhuis te bekijken, of vraag direct een datum aan.',
    secondaryLabel: 'Bezichtiging aanvragen',
  },
};

export const locationPage = {
  title: 'Ligging & omgeving',
  lead: 'Het clubhuis ligt in een bosrijke omgeving aan de Huijbergsebaan, aan de rand van Bergen op Zoom en vlak bij de A4 en de A58.',
  access: [
    {
      title: 'Met de auto',
      text: 'Het clubhuis ligt extreem dicht bij de op- en afritten van de A4 en de A58 en is daardoor snel te bereiken. Parkeren kan op het terrein. Bij grote groepen vragen we u de auto’s zo compact mogelijk te parkeren.',
    },
    {
      title: 'Met de fiets',
      text: 'Het clubhuis is vanuit het centrum van Bergen op Zoom goed per fiets te bereiken.',
    },
    {
      title: 'Met het openbaar vervoer',
      text: 'Plan uw reis via 9292.nl. Vanaf de dichtstbijzijnde bushalte is het nog een korte wandeling.',
    },
  ] as readonly TitledText[],
  surroundings: {
    title: 'In het groen',
    text: 'Het clubhuis ligt in een bosrijke omgeving, ideaal voor een wandeling tijdens de pauze of een activiteit in de buitenlucht. Het centrum van Bergen op Zoom met winkels en supermarkten ligt op fietsafstand.',
    photo: <PhotoSlot>{ src: 'images/groot-gebouw', alt: 'Het clubhuis tussen de hoge bomen' },
  },
};

export const ratesPage = {
  title: 'Tarieven & info',
  lead: <Copy>{
    long: 'Alles wat u moet weten over de kosten, de regels en het verloop van een verhuur.',
    short: 'De kosten, de regels en het verloop van een verhuur.',
  },
  ratesIntro: <Copy>{
    long: 'Prijs per dag, inclusief gas, water en elektra bij normaal gebruik.',
    short: 'Per dag, inclusief gas, water en elektra.',
  },
  commercial: {
    /** Shown on each price card, before the commercial price. */
    label: 'Commercieel (school of bedrijf)',
    shortLabel: 'Commercieel',
  },
  infoBoxes: [
    {
      icon: 'clock',
      title: <Copy>{ long: 'Commercieel tarief', short: 'Commercieel:' },
      text: <Copy>{
        long: `Scholen en bedrijven betalen ${commercialPercentage}% extra: ${commercialPrices.long}. De prijs is per dag, ook als u maar een deel van de dag komt. Bij uw aanvraag kiest u de dagdelen (ochtend, middag, avond) waarin u er bent, tussen ${building.earliestStart} en ${building.latestEnd} uur.`,
        short: `scholen en bedrijven betalen ${commercialPercentage}% extra (${commercialPrices.short}). Dagdelen geven alleen aan wanneer u er bent.`,
      },
    },
    {
      icon: 'shield',
      title: <Copy>{ long: 'Kosteloos annuleren', short: 'Kosteloos annuleren:' },
      text: <Copy>{
        long: `Tot ${freeCancellationWeeks} weken voor aanvang annuleert u zonder kosten. U betaalt geen borg.`,
        short: `tot ${freeCancellationWeeks} weken voor aanvang. Geen borg.`,
      },
    },
  ] as const,
  conditionsTitle: 'Voorwaarden',
  conditions: <readonly Copy[]>[
    {
      long: 'Het clubhuis is uitsluitend overdag te huur. Overnachten in de gebouwen of op het terrein is niet mogelijk.',
      short: 'Alleen overdag. Overnachten is niet mogelijk.',
    },
    {
      long: `Maximaal ${building.capacity} personen tegelijk op het terrein.`,
      short: `Maximaal ${building.capacity} personen tegelijk.`,
    },
    {
      long: 'Het clubhuis heeft een maatschappelijke bestemming. Wij controleren vooraf of uw activiteit daarbij past.',
      short: 'Uw activiteit past bij de maatschappelijke bestemming.',
    },
  ],
  includedTitle: 'Inbegrepen',
  included: <readonly Copy[]>[
    { long: 'Gas, water en elektra bij normaal gebruik' },
    {
      long: 'Gebruik van de gehuurde gebouwen, inclusief keuken en toiletten',
      short: 'De gehuurde gebouwen, met keuken en toiletten',
    },
    {
      long: 'Gebruik van het buitenterrein en de kampvuurplek',
      short: 'Buitenterrein en kampvuurplek',
    },
  ],
  rulesTitle: 'Huisregels',
  rules: <readonly Copy[]>[
    {
      long: `De gebouwen worden uiterlijk om ${building.latestEnd} uur verlaten, zodat de buren niet worden gestoord.`,
      short: `Uiterlijk om ${building.latestEnd} uur vertrekken.`,
    },
    { long: 'Overnachten is niet toegestaan.' },
    { long: 'Roken is in de gebouwen niet toegestaan.', short: 'Niet roken in de gebouwen.' },
    {
      long: 'Open vuur is alleen toegestaan op de kampvuurplek.',
      short: 'Open vuur alleen op de kampvuurplek.',
    },
    {
      long: 'Afval scheidt u en neemt u mee of deponeert u in de daarvoor bestemde containers.',
      short: 'Afval scheiden en meenemen of in de containers.',
    },
    {
      long: 'De gebouwen worden bezemschoon en opgeruimd opgeleverd.',
      short: 'Bezemschoon en opgeruimd opleveren.',
    },
    {
      long: 'Schade meldt u direct aan de beheerder.',
      short: 'Schade direct melden aan de beheerder.',
    },
  ],
  faqTitle: 'Veelgestelde vragen',
  faq: <readonly FaqItem[]>[
    {
      question: 'Kunnen we ook blijven overnachten?',
      answer: {
        long: 'Nee, het clubhuis wordt alleen overdag verhuurd. Overnachten in de gebouwen of op het terrein is niet mogelijk.',
      },
    },
    {
      question: 'Kunnen we ook maar één gebouw huren?',
      answer: {
        long: 'Ja, u kunt kiezen voor het grote gebouw, het kleine gebouw of beide. Geef bij uw aanvraag de gewenste begin- en eindtijd door.',
        short: 'Ja, u kunt kiezen voor het grote gebouw, het kleine gebouw of beide.',
      },
    },
    {
      question: 'Is er een beheerder aanwezig?',
      answer: {
        long: 'De sleutel en de staat van de gebouwen worden voor en na afloop met u doorgenomen. Tijdens uw huurperiode bent u telefonisch of per e-mail bereikbaar voor vragen.',
        short: 'De sleutel en de staat van de gebouwen worden voor en na afloop met u doorgenomen.',
      },
    },
    {
      question: 'Mogen wij een eigen kok of cateraar meenemen?',
      answer: {
        long: 'Ja, de keukens mogen gebruikt worden door uw eigen kok of cateraar. Houd er rekening mee dat kookgerei en servies niet aanwezig zijn.',
        short: 'Ja. Kookgerei en servies zijn niet aanwezig.',
      },
    },
    {
      question: 'Wat gebeurt er als we moeten annuleren?',
      answer: {
        long: `Annuleren kan kosteloos tot ${freeCancellationWeeks} weken voor aanvang. Daarna brengen we de huur in rekening. Neem bij vragen contact op.`,
        short: `Annuleren kan kosteloos tot ${freeCancellationWeeks} weken voor aanvang.`,
      },
    },
  ],
};

export const bookingPage = {
  title: 'Reserveren',
  lead: 'Stel uw dag samen en zie meteen wat u betaalt. De aanvraag is vrijblijvend: u betaalt pas na ondertekening van de overeenkomst.',
  sections: {
    rental: 'Wat wilt u huren?',
    group: 'Wat voor groep bent u?',
    when: 'Wanneer?',
    details: 'Uw gegevens',
  },
  perDay: 'per dag',
  daypartsLabel: 'Dagdelen *',
  daypartsHint: 'De prijs is per dag. Kies de dagdelen waarin u er bent.',
  daypartsError: 'Kies minstens één dagdeel.',
  daypartsGapError:
    'Kies dagdelen die op elkaar aansluiten: ochtend en avond zonder middag kan niet.',
  daypartTaken: 'Niet beschikbaar',
  daypartsTakenNotice:
    'Een of meer dagdelen zijn al verhuurd op deze datum. Kies een ander dagdeel of een andere datum.',
  slotTakenError:
    'Een van de gekozen dagdelen is net verhuurd. Kies een ander dagdeel of een andere datum en verstuur uw aanvraag opnieuw.',
  remarksHint:
    'Wat voor activiteit plant u? Andere aankomst- of vertrektijden binnen uw dagdelen kunt u hier ook kwijt.',
  buildingError: 'Kies het gebouw dat u wilt huren.',
  groupTypeError: 'Kies het type groep.',
  commercialTag: `Commercieel · +${commercialPercentage}%`,
  nonCommercialTag: 'Niet-commercieel',
  groupExplainer: 'Scholen en bedrijven betalen het commerciële tarief.',
  /** Shown beside the day rate on a building card, so the amount is never taken for another tariff. */
  rate: { normal: 'normaal tarief', commercial: 'commercieel tarief' },
  price: {
    title: 'Uw prijsberekening',
    nothingChosen: 'Nog niets gekozen',
    nonCommercialBadge: 'Niet-commercieel tarief',
    commercialBadge: 'Commercieel tarief',
    dayLabel: '1 dag',
    surchargeLabel: `Commerciële toeslag (${commercialPercentage}%)`,
    includedLabel: 'Gas, water en elektra',
    includedValue: 'inbegrepen',
    rentTitle: 'Uw huurprijs',
    fullAmountNote: 'Dit is het volledige bedrag. Geen borg, geen bijkomende kosten.',
    barIncludedNote: 'alles inbegrepen',
    openBreakdown: 'Prijsopbouw',
    closeBreakdown: 'Prijsopbouw sluiten',
    emptyBoth: 'Kies een gebouw en het type groep. Dan rekenen we direct uit wat u betaalt.',
    emptyBuilding: 'Kies nog wat u wilt huren. Dan rekenen we direct uit wat u betaalt.',
    emptyGroupType: 'Kies nog het type groep. Dan rekenen we direct uit wat u betaalt.',
  },
  payment: {
    title: 'Wanneer betaalt u wat?',
    now: { title: 'Nu: aanvraag versturen', text: `${formatEuro(0, true)} · vrijblijvend` },
    confirm: {
      title: 'Bevestiging',
      text: 'Wij controleren de datum en sturen u de overeenkomst.',
    },
    // TODO: verify when the rent is due. Assumed: after signing.
    signed: { title: 'Na ondertekening', rentLabel: 'Huur', rentPending: 'U betaalt de huur' },
    cancelPrefix: 'Kosteloos annuleren tot en met',
  },
  notice: 'Het clubhuis is alleen overdag te huur. Overnachten is niet mogelijk.',
  questionsTitle: 'Vragen voor u begint?',
  groupTypes: [
    { value: 'family', label: 'Gezin of familie', commercial: false },
    { value: 'school', label: 'School', commercial: true },
    { value: 'business', label: 'Bedrijf', commercial: true },
    { value: 'other', label: 'Anders', commercial: false },
  ] as const,
};

export const lockAccessPage = {
  eyebrow: 'Sloten',
  title: 'Toegang aanvragen',
  lead: 'Kies een categorie en geef aan welke sloten je wanneer nodig hebt.',
  locks: [
    { id: 'voordeur-grote-gebouw', name: 'Voordeur grote gebouw', place: 'Grote gebouw' },
    { id: 'voordeur-kleine-gebouw', name: 'Voordeur kleine gebouw', place: 'Kleine gebouw' },
    {
      id: 'magazijn-binnendeur',
      name: 'Magazijn binnendeur',
      place: 'Magazijn, vanuit het gebouw',
    },
    { id: 'magazijn-buitendeur', name: 'Magazijn buitendeur', place: 'Magazijn, vanaf buiten' },
  ] as readonly { readonly id: LockId; readonly name: string; readonly place: string }[],
  checking: 'Even controleren of je bent ingelogd…',
  locksHint: 'Kies alle sloten die je nodig hebt. Je kunt er meerdere kiezen.',
  selectAll: 'Alle sloten kiezen',
  selectNone: 'Alles deselecteren',
  blocked: {
    title: 'Het clubhuis is in deze periode verhuurd',
    hint: 'Voor deze tijden kun je geen toegang aanvragen. Het uur voor en na de verhuur is meegerekend. Kies een andere periode.',
    overlapsOne: 'Je periode overlapt met 1 verhuurde tijd.',
    overlapsMany: 'Je periode overlapt met {count} verhuurde tijden.',
    failed:
      'De verhuurde tijden konden niet worden geladen. Je kunt je aanvraag wel versturen: we controleren hem bij het versturen.',
  },
  endMidnightHint: '00:00 is het einde van de gekozen dag.',
  reasonLabel: 'Toelichting',
  reasonHint:
    'Bijvoorbeeld de opkomst, de klus of het materiaal dat je ophaalt. Het bestuur leest dit bij het beoordelen.',
  late: {
    title: 'Toegang na 22.00 uur wordt standaard geweigerd',
    text: 'Aanvragen voor toegang na 22.00 uur (ook in de nacht, tot 08.00 uur) worden afgewezen, tenzij uit de toelichting duidelijk blijkt waarom de toegang na dat uur nodig is en waarom het niet vóór 22.00 uur kan. Een weekendkamp is daar een voorbeeld van. Leg het hieronder uit.',
  },
  reasonMinLength: 10,
  reasonMaxLength: 500,
  errors: {
    locks: 'Kies minstens één slot.',
    category: 'Kies een categorie.',
    saturday: 'Kies een zaterdag voor je draaidag.',
    startMissing: 'Vul een startdatum en starttijd in.',
    startPast: 'De starttijd ligt in het verleden.',
    startAmbiguous:
      'Deze starttijd komt die dag twee keer voor, omdat de klok dan een uur teruggaat. Kies een ander tijdstip.',
    endMissing: 'Vul een einddatum en eindtijd in.',
    endBeforeStart: 'De eindtijd moet na de starttijd liggen.',
    endTooFar: 'Kies een eindmoment binnen twee jaar.',
    checkStart: 'Controleer de startdatum en starttijd.',
    checkEnd: 'Controleer de eindtijd en bij een kamp ook de einddatum.',
    endAmbiguous:
      'Deze eindtijd komt die dag twee keer voor, omdat de klok dan een uur teruggaat. Kies een ander tijdstip.',
    reason: 'Vertel kort waarvoor je toegang nodig hebt.',
    submit: 'Het versturen is niet gelukt. Probeer het later opnieuw.',
    sessionExpired:
      'Je bent niet meer ingelogd, dus je aanvraag is niet verstuurd. Log opnieuw in en verstuur hem daarna nog een keer.',
    signInAgain: 'Opnieuw inloggen (opent in een nieuw tabblad)',
    boldUserNotFound:
      'Je aanvraag is niet verstuurd, want Bold kent geen account met het e-mailadres waarmee je bent ingelogd.',
    boldUserNotFoundFor:
      'Je aanvraag is niet verstuurd, want Bold kent geen account met het e-mailadres waarmee je bent ingelogd ({email}).',
    periodReserved:
      'In deze periode is het clubhuis verhuurd, dus je kunt er geen toegang voor aanvragen. Kies een andere periode.',
    boldUserNotFoundFix: 'Gebruik in Bold hetzelfde e-mailadres, of laat het ons weten via het',
    contactLink: 'contactformulier',
    contactLinkNote: '(opent in een nieuw tabblad)',
  },
  sent: {
    title: 'Aanvraag verstuurd',
    text: 'Het bestuur bekijkt hem zo snel mogelijk.',
    status: 'Openstaand',
    again: 'Nog een aanvraag indienen',
    sameLocks: 'Zelfde sloten, andere periode',
  },
  how: {
    title: 'Zo werkt het',
    steps: [
      {
        title: 'Je dient de aanvraag in',
        text: 'Kies één dag per aanvraag. Voor een kamp kun je meerdere dagen kiezen.',
      },
      {
        title: 'Het bestuur beoordeelt hem',
        text: 'Het bestuur van de stichting keurt de aanvraag goed of wijst hem af, soms met een toelichting.',
      },
      {
        title: 'Je krijgt een e-mail',
        text: 'Na goedkeuring geldt je toegang alleen voor de gekozen sloten en periode.',
      },
    ],
    tipTitle: 'Vraag op tijd aan.',
    tip: 'Kies een starttijd ruim om je komst heen, zodat je niet voor een dichte deur staat.',
  },
};

export const contactPage = {
  title: 'Contact',
  lead: 'Heeft u een vraag of wilt u het clubhuis eerst bekijken? Laat het ons weten via het formulier.',
  subjects: [
    { value: 'question', label: 'Vraag over de verhuur' },
    { value: 'viewing', label: 'Clubhuis bekijken' },
    { value: 'other', label: 'Anders' },
  ] as const,
  requiredNote: 'Alle velden zijn verplicht, behalve telefoonnummer.',
  links: {
    location: {
      path: '/ligging',
      title: 'Waar ligt het clubhuis?',
      text: 'Adres, route en parkeren',
      photo: 'images/terrein-gebouwen',
    },
    booking: {
      path: '/reserveren',
      title: 'Het clubhuis huren?',
      text: 'Doe een vrijblijvende aanvraag',
    },
  },
};

export const accessRequestsPage = {
  eyebrow: 'Beheer',
  title: 'Toegangsaanvragen',
  lead: 'Leden van de vereniging vragen via het formulier toegang aan tot een of meer sloten. Keur een aanvraag goed of wijs hem af, met een toelichting voor de aanvrager.',
  tabs: [
    { id: 'pending', label: 'Openstaand', adjective: 'openstaande' },
    { id: 'approved', label: 'Goedgekeurd', adjective: 'goedgekeurde' },
    { id: 'rejected', label: 'Afgewezen', adjective: 'afgewezen' },
    { id: 'all', label: 'Alle', adjective: '' },
  ] as const,
  statusLabels: {
    pending: 'Openstaand',
    approved: 'Goedgekeurd',
    rejected: 'Afgewezen',
  } as const,
  loading: 'Aanvragen laden…',
  loadFailed: {
    title: 'De aanvragen konden niet worden geladen',
    text: 'Er is niets gewijzigd. Probeer het opnieuw.',
    codeHint: 'Blijft het misgaan, geef dan deze code door aan de beheerder van de site:',
    code: 'Code',
    retry: 'Opnieuw proberen',
  },
  forbidden: {
    title: 'Je mag geen toegangsaanvragen beheren',
    textBefore: 'Je bent ingelogd als',
    textAfter:
      'maar dit account hoort niet bij de groep die aanvragen beoordeelt. Vraag het bestuur om je toe te voegen en log daarna opnieuw in.',
    home: 'Naar de website',
  },
  reserved: {
    title: 'Let op: het clubhuis is in deze periode verhuurd',
    short: 'Clubhuis verhuurd',
    text: 'Deze aanvraag is gedaan of goedgekeurd vóór de reservering. Er is niets gewijzigd; jij beslist of de toegang blijft staan.',
    periods: 'Verhuurd, met een uur ervoor en erna',
    open: 'Reservering bekijken',
    unavailable:
      'Er kon niet worden gecontroleerd of het clubhuis in deze periode is verhuurd. Dat betekent niet dat het vrij is: kijk bij de reserveringen.',
  },
  own: {
    title: 'Dit is je eigen aanvraag.',
    text: 'Een ander bestuurslid moet hierover beslissen.',
    tag: 'Eigen aanvraag',
  },
  errors: {
    unavailable:
      'Het opslaan kon niet worden bevestigd. Controleer de aanvraag in de lijst en probeer het daarna nog eens.',
    sessionExpired:
      'Je bent niet meer ingelogd, dus het besluit is niet opgeslagen. Log opnieuw in en sla het daarna nog een keer op.',
    signInAgain: 'Opnieuw inloggen (opent in een nieuw tabblad)',
    forbidden:
      'Je mag dit besluit niet nemen. Het is een aanvraag van jezelf, of je mag aanvragen niet meer beheren.',
    conflict:
      'Deze aanvraag is net door iemand anders gewijzigd. De lijst is bijgewerkt: bekijk de aanvraag en neem zo nodig opnieuw een besluit.',
    notFound: 'Deze aanvraag bestaat niet meer. De lijst is bijgewerkt.',
    removed: 'verwijderd',
    refreshFailed:
      'De lijst kon niet worden bijgewerkt, dus wat je ziet is misschien niet meer actueel. Werk de lijst bij voordat je een besluit neemt.',
    refreshRetry: 'Lijst bijwerken',
    blocked: 'Werk eerst de lijst bij: die kon niet worden vernieuwd.',
    partialFailed: 'Niet opgeslagen:',
    partialRetry: 'Open die aanvraag en probeer het opnieuw.',
    boldUserNotFound:
      'Er is geen Bold-account met het e-mailadres van de aanvrager, dus de toegang kan niet worden gezet. Vraag de aanvrager om Bold met dit e-mailadres te gebruiken. Er is niets opgeslagen.',
    boldUserAmbiguous:
      'Meerdere Bold-accounts hebben het e-mailadres van de aanvrager, dus de toegang kan niet worden gezet. Er is niets opgeslagen. Vraag de beheerder van Bold om dit na te kijken.',
    boldUserChanged:
      'Het Bold-account bij dit e-mailadres is gewijzigd. Wijs de aanvraag eerst af, zodat de oude toegang verdwijnt, en keur daarna opnieuw goed. Er is niets opgeslagen.',
    periodNotSupported:
      'Deze periode begint of eindigt in het dubbele uur bij het einde van de zomertijd, en daar kan Bold niet mee overweg. Wijs de aanvraag af en vraag de aanvrager een ander tijdstip te kiezen. Er is niets opgeslagen.',
    boldUnavailable: 'Bold is nu niet bereikbaar. Er is niets opgeslagen. Probeer het zo nog eens.',
    lockAccessPendingLabel:
      'Toegang in Bold nog niet bijgewerkt, open de aanvraag en probeer het opnieuw:',
    lockAccessFailed:
      'Het besluit is opgeslagen, maar de toegang in Bold is nog niet bijgewerkt. Open de aanvraag en kies "Opnieuw proberen" bij de toegang in Bold.',
  },
  /** The access in Bold, as the details of a request show it. */
  lockAccess: {
    title: 'Toegang in Bold',
    states: {
      granted: 'staat klaar',
      expired: 'verlopen',
      removed: 'geen toegang',
      failed: 'bijwerken mislukt',
      missing: 'nog niet ingesteld',
    },
    failedNote:
      'Bold is nog niet in orde. Een goedkeuring wordt pas gemaild als de toegang klaarstaat. Blijft een deur mislukt, kijk dan in het Bold-portaal of daar een onbekende toegang voor deze persoon staat, verwijder die en probeer het opnieuw.',
    retry: 'Opnieuw proberen',
    synced: 'De toegang in Bold is bijgewerkt.',
    syncedNotMailed:
      'De aanvrager is nog niet gemaild: laat {name} het besluit zelf weten, of keur de aanvraag opnieuw goed met e-mail.',
  },
  /** A link to a request that is not in the list: mistyped, or the request is gone. */
  requestNotFound: {
    title: 'Aanvraag niet gevonden',
    text: 'Deze aanvraag bestaat niet (meer). Controleer de link, of kies een aanvraag in de lijst.',
    back: 'Naar alle aanvragen',
  },
  /** Sharing the address of the open request with another manager. */
  copyLink: {
    label: 'Link kopiëren',
    done: 'Link gekopieerd',
    failed: 'Kopiëren lukte niet. Kopieer de link uit de adresbalk.',
  },
  /** The banner after a decision. */
  banner: {
    close: 'Melding sluiten',
    undo: 'Ongedaan maken',
  },
  /** "Ongedaan maken": the decision form with the opposite of the decision just saved. */
  reversal: {
    eyebrow: 'Besluit terugdraaien',
    title: 'Je draait het besluit van zojuist terug.',
    note: 'Het formulier staat op het tegenovergestelde besluit: {verb}. Controleer het en sla op; er is nog niets gewijzigd.',
    same: 'Je kiest {verb}, net als het besluit van zojuist: dat blijft zo, met de toelichting die je nu geeft. Er is nog niets gewijzigd.',
    recordsRejection:
      'Let op: dit legt een afwijzing vast. De aanvraag gaat niet terug naar openstaand.',
  },
  noMail: 'Er is geen e-mail verstuurd',
  /** What the toast says about the e-mail the manager asked for. */
  mail: {
    sent: 'E-mail verstuurd naar',
    alreadySent: 'E-mail was al verstuurd naar',
    failed: 'De e-mail kon niet worden verstuurd',
    someFailed: 'Niet alle e-mails konden worden verstuurd',
    tellThem: 'laat {name} het besluit zelf weten',
    tellThemRemaining: 'Laat {name} de overige besluiten zelf weten.',
    cannotRecall: 'Een verstuurde e-mail haal je met ongedaan maken niet terug.',
  },
};

/** The management page for reservations (`/beheer/reserveringen`). */
export const reservationsPage = {
  eyebrow: 'Beheer',
  title: 'Reserveringen',
  lead: 'Aanvragen voor het clubhuis komen binnen via het reserveringsformulier. Keur een aanvraag goed of wijs hem af, rond een reservering af of annuleer hem, en voeg een reservering toe die telefonisch of per e-mail binnenkwam.',
  add: 'Reservering toevoegen',
  tabs: [
    { id: 'requested', label: 'Aangevraagd', adjective: 'aangevraagde' },
    { id: 'approved', label: 'Goedgekeurd', adjective: 'goedgekeurde' },
    { id: 'completed', label: 'Afgerond', adjective: 'afgeronde' },
    { id: 'rejected', label: 'Afgewezen', adjective: 'afgewezen' },
    { id: 'cancelled', label: 'Geannuleerd', adjective: 'geannuleerde' },
    { id: 'all', label: 'Alle', adjective: '' },
  ] as const,
  statusLabels: {
    requested: 'Aangevraagd',
    approved: 'Goedgekeurd',
    completed: 'Afgerond',
    rejected: 'Afgewezen',
    cancelled: 'Geannuleerd',
  } as const,
  /** The buttons per status: what a reservation can become. */
  actions: {
    approved: 'Goedkeuren',
    rejected: 'Afwijzen',
    completed: 'Afronden',
    cancelled: 'Annuleren',
    requested: 'Terug naar aangevraagd',
  } as const,
  sources: { form: 'Via het formulier', manager: 'Door beheer toegevoegd' } as const,
  conflicts: {
    short: 'Toegang aangevraagd',
    title: 'Let op: er is toegang aangevraagd in deze periode',
    text: 'Deze reservering houdt leden uit het clubhuis, maar voor onderstaande periodes is toegang aangevraagd of goedgekeurd. Er is niets aangepast; het bestuur beslist wat er met die toegang gebeurt.',
    status: { pending: 'aangevraagd', approved: 'goedgekeurd' } as const,
    open: 'Toegangsaanvraag bekijken',
    unavailable:
      'Er kon niet worden gecontroleerd of er toegang is aangevraagd in deze periode. Dat betekent niet dat er niets is: kijk bij de toegangsaanvragen.',
  },
  groupTypes: {
    family: 'Gezin of familie',
    school: 'School',
    business: 'Bedrijf',
    other: 'Anders',
  } as const,
  loading: 'Reserveringen laden…',
  loadFailed: {
    title: 'De reserveringen konden niet worden geladen',
    text: 'Er is niets gewijzigd. Probeer het opnieuw.',
    codeHint: 'Blijft het misgaan, geef dan deze code door aan de beheerder van de site:',
    code: 'Code',
    retry: 'Opnieuw proberen',
  },
  forbidden: {
    title: 'Je mag geen reserveringen beheren',
    textBefore: 'Je bent ingelogd als',
    textAfter:
      'maar dit account hoort niet bij de groep die reserveringen beheert. Vraag het bestuur om je toe te voegen en log daarna opnieuw in.',
    home: 'Naar de website',
  },
  empty: {
    title: 'Geen reserveringen',
    text: 'Er is hier niets te zien.',
    adjectiveTitle: 'Geen {adjective} reserveringen',
  },
  noSelection: {
    title: 'Geen reservering geselecteerd',
    text: 'Kies een reservering in de lijst om de details te zien en de status te wijzigen.',
  },
  notFound: {
    title: 'Deze reservering bestaat niet meer',
    text: 'De lijst is bijgewerkt.',
  },
  back: 'Terug naar de lijst',
  panel: {
    renter: 'Huurder',
    rental: 'Reservering',
    history: 'Verloop',
    remarks: 'Opmerkingen',
    noRemarks: 'Geen opmerkingen',
    edit: 'Gegevens wijzigen',
    guests: 'personen',
    building: 'Gebouw',
    group: 'Soort groep',
    organisation: 'Organisatie',
    email: 'E-mailadres',
    phone: 'Telefoonnummer',
    submitted: 'Binnengekomen op',
    source: 'Hoe',
    holds: 'Deze reservering houdt de dagdelen vast.',
    holdsNothing: 'Deze reservering houdt geen dagdelen vast.',
    lastChange: 'Laatste wijziging',
    noActions: 'Een afgewezen of geannuleerde reservering heeft geen volgende stap.',
  },
  history: {
    submitted: 'Aangevraagd via het formulier',
    added: 'Toegevoegd door {by} als {to}',
    'status-changed': '{by}: {from} → {to}',
    undone: '{by} maakte ongedaan: {from} → {to}',
    edited: '{by} wijzigde de gegevens',
    mailSent: 'Huurder gemaild',
    mailFailed: 'Mail aan huurder niet verstuurd',
    unknownBy: 'Beheer',
  },
  status: {
    legend: 'Nieuwe status',
    comment: 'Toelichting',
    optional: '(niet verplicht)',
    commentHint:
      'Wordt bij de reservering bewaard en staat in de e-mail aan de huurder, als je die verstuurt.',
    count: '{count} van maximaal {max} tekens',
    max: 1000,
    notify: 'Stuur de huurder een e-mail over deze wijziging',
    notifyHint:
      'De e-mail is in het Nederlands en spreekt de huurder aan met u. Een verstuurde e-mail haal je niet terug.',
    notifyNone: 'Er gaat geen e-mail naar de huurder.',
    save: 'Opslaan',
    saving: 'Opslaan…',
    cancel: 'Annuleren',
    holdNote:
      'Goedgekeurd en afgerond houden de dagdelen vast: een andere reservering kan die dag dan niet meer.',
    undoLabel: 'Laatste wijziging ongedaan maken',
    undoNote: 'Zet de reservering terug naar {status}.',
    retryMail: 'E-mail opnieuw proberen',
    retryMailNote: 'De e-mail over de laatste wijziging kon niet worden verstuurd.',
  },
  banner: {
    close: 'Melding sluiten',
    undo: 'Ongedaan maken',
  },
  toast: {
    changed: 'Reservering van {name} is nu {status}.',
    undone: 'De wijziging is ongedaan gemaakt: de reservering van {name} is weer {status}.',
    added: 'De reservering van {name} is toegevoegd als {status}.',
    edited: 'De gegevens van {name} zijn gewijzigd.',
    mailSent: 'De huurder is per e-mail op de hoogte gebracht.',
    mailFailed:
      'De e-mail aan de huurder kon niet worden verstuurd. Open de reservering om het opnieuw te proberen.',
    mailGone: 'Een verstuurde e-mail haal je met ongedaan maken niet terug.',
  },
  form: {
    addTitle: 'Reservering toevoegen',
    editTitle: 'Gegevens wijzigen',
    addLead:
      'Voor een reservering die telefonisch of per e-mail binnenkwam. Er wordt geen e-mail verstuurd.',
    editLead: 'Alle gegevens worden vervangen door wat je hier invult. De status verandert niet.',
    startStatus: 'Begint als',
    startStatuses: { requested: 'Aangevraagd', approved: 'Goedgekeurd (houdt de dagdelen vast)' },
    name: 'Naam',
    organisation: 'Organisatie',
    email: 'E-mailadres',
    phone: 'Telefoonnummer',
    building: 'Gebouw',
    groupType: 'Soort groep',
    date: 'Datum',
    dayparts: 'Dagdelen',
    guests: 'Aantal personen',
    remarks: 'Opmerkingen',
    optional: '(niet verplicht)',
    choose: 'Kies…',
    save: 'Opslaan',
    saving: 'Opslaan…',
    cancel: 'Annuleren',
    problems: 'Controleer de gegevens.',
    maxGuests: 45,
    errors: {
      name: 'Vul een naam in.',
      email: 'Vul een geldig e-mailadres in.',
      building: 'Kies een gebouw.',
      groupType: 'Kies een soort groep.',
      date: 'Kies een datum.',
      pastDate: 'Kies vandaag of een datum in de toekomst.',
      dayparts: 'Kies minstens één dagdeel.',
      daypartsGap:
        'Kies dagdelen die op elkaar aansluiten: ochtend en avond zonder middag kan niet.',
      guests: 'Vul een aantal tussen 1 en 45 in.',
    },
  },
  errors: {
    unavailable:
      'Het opslaan kon niet worden bevestigd. De lijst is bijgewerkt: controleer de reservering en probeer het daarna nog eens.',
    sessionExpired:
      'Je bent niet meer ingelogd, dus er is niets opgeslagen. Log opnieuw in en probeer het daarna nog een keer.',
    signInAgain: 'Opnieuw inloggen (opent in een nieuw tabblad)',
    forbidden: 'Je mag reserveringen niet meer wijzigen. Er is niets opgeslagen.',
    stale:
      'Deze reservering is net door iemand anders gewijzigd. De lijst is bijgewerkt: bekijk de reservering opnieuw en probeer het dan nog eens. Er is niets opgeslagen.',
    notFound: 'Deze reservering bestaat niet meer. De lijst is bijgewerkt.',
    transition:
      'De reservering kan niet naar die status: ze is in de tussentijd gewijzigd. De lijst is bijgewerkt: bekijk de reservering opnieuw. Er is niets opgeslagen.',
    slotTaken:
      'Een andere reservering houdt al een van deze dagdelen vast: {dayparts}. Er is niets opgeslagen. Kies een ander dagdeel of een andere datum, of annuleer eerst de andere reservering.',
    submissionConflict:
      'Er bestaat al een reservering die bij dit formulier hoort, maar met andere gegevens. De lijst is bijgewerkt: controleer die reservering. Er is niets opgeslagen.',
    slotTakenUnknown: 'dagdelen die al zijn vergeven',
    validation: 'De gegevens zijn niet aangenomen. Controleer ze en probeer het opnieuw.',
    refreshFailed:
      'De lijst kon niet worden bijgewerkt, dus wat je ziet is misschien niet meer actueel. Werk de lijst bij voordat je verder gaat.',
    refreshRetry: 'Lijst bijwerken',
    blocked: 'Werk eerst de lijst bij: die kon niet worden vernieuwd.',
  },
};
