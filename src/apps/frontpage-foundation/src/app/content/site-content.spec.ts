import {
  building,
  buildingLabels,
  commercialRate,
  commercialSurcharge,
  dayparts,
  formatEuro,
  freeCancellationWeeks,
  lowestRate,
  rentalOption,
  rentalOptions,
  home,
  bookingPage,
  ratesPage,
  foundation,
  workspaceDomainsText,
} from './site-content';

describe('site content', () => {
  it('names both Workspace domains for sign-in copy', () => {
    expect(foundation.workspaceDomains).toEqual(['scpp.nl', 'blokhutdewildert.nl']);
    expect(workspaceDomainsText).toBe('@scpp.nl of @blokhutdewildert.nl');
  });

  it('formats euros with and without cents', () => {
    expect(formatEuro(75)).toBe('€ 75');
    expect(formatEuro(75, true)).toBe('€ 75,00');
  });

  it('rents the large building for 100, the small one for 75 and both for 150 euro per day', () => {
    expect(rentalOptions.map((option) => option.id)).toEqual(['groot', 'klein', 'beide']);
    expect(rentalOptions.map((option) => option.amount)).toEqual([100, 75, 150]);
    expect(lowestRate()).toBe(75);
    expect(rentalOption('beide').amount).toBe(150);
  });

  it('shows amounts with cents when they have them', () => {
    expect(formatEuro(112.5)).toBe('€ 112,50');
    expect(formatEuro(112.5, true)).toBe('€ 112,50');
    expect(formatEuro(100)).toBe('€ 100');
  });

  it('adds 50% for commercial renters', () => {
    expect(commercialSurcharge).toBe(0.5);
    expect(rentalOptions.map((option) => commercialRate(option.amount))).toEqual([150, 112.5, 225]);
  });

  it('marks schools and companies as commercial', () => {
    const commercial = Object.fromEntries(
      bookingPage.groupTypes.map((type) => [type.value, type.commercial]),
    );
    expect(commercial).toEqual({ family: false, school: true, business: true, other: false });
  });

  it('still names the outdoor area for reservations that hold it', () => {
    expect(buildingLabels).toEqual({
      groot: 'Groot gebouw',
      klein: 'Klein gebouw',
      beide: 'Beide gebouwen',
      terrein: 'Alleen het buitenterrein',
    });
  });

  it('uses unique option ids', () => {
    const ids = rentalOptions.map((option) => option.id);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it('reads every displayed price from the rental options', () => {
    const fact = home.facts.find((item) => item.icon === 'tag');
    expect(fact?.title.long).toBe(`Vanaf ${formatEuro(lowestRate())}`);
    expect(fact?.text).toBe('per dag');
    expect(fact?.title.long).toBe('Vanaf € 75');
  });

  it('does not mention a deposit, except to say there is none', () => {
    const copy = JSON.stringify({ ratesPage, bookingPage }).replace(/geen borg/gi, '');
    expect(copy).not.toMatch(/borg|deposit/i);
  });

  it('keeps the cancellation notice and rental hours in sync with the booking rules', () => {
    expect(ratesPage.cancellation).toContain(`${freeCancellationWeeks} weken`);
    expect(ratesPage.noticeTitle).toBe('Geen borg.');
    for (const hour of [building.earliestStart, building.latestEnd]) {
      expect(
        ratesPage.conditions.some((item) => item.long.includes(hour) && item.short?.includes(hour)),
      ).toBe(true);
    }
  });

  it('keeps the dagdelen unique, in day order and inside the opening hours', () => {
    const ids = dayparts.map((part) => part.id);
    expect(new Set(ids).size).toBe(ids.length);
    expect(dayparts[0].from).toBe(building.earliestStart);
    expect(dayparts[dayparts.length - 1].to).toBe(building.latestEnd);
    dayparts.forEach((part, index) => {
      expect(part.from < part.to).toBe(true);
      if (index > 0) {
        expect(part.from >= dayparts[index - 1].to).toBe(true);
      }
    });
  });

  it('uses the free cancellation window in the FAQ answer', () => {
    const answer = ratesPage.faq.find((item) => item.question.includes('annuleren'))?.answer;
    expect(answer?.long).toContain(`${freeCancellationWeeks} weken`);
  });
});
