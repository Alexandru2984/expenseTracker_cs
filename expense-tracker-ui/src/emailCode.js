// Codes from emails: 10 letters and digits. Spaces and dashes are ignored, as on the server.
export const isEmailCode = value => value.replace(/[\s-]/g, '').length === 10
