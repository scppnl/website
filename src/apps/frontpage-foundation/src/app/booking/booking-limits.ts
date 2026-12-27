/** The same limits as the booking API enforces. */
export const bookingLimits = {
  name: 200,
  organisation: 200,
  phone: 50,
  remarks: 2000,
} as const;

export const tooLongMessage = (max: number): string => `Gebruik maximaal ${max} tekens.`;
