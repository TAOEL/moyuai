export class ModuleTrustError extends Error {
  constructor(
    readonly code: string,
    message: string,
  ) {
    super(message);
    this.name = "ModuleTrustError";
  }
}

export class ModuleTrustConfigError extends ModuleTrustError {
  constructor(code: string, message: string) {
    super(code, message);
    this.name = "ModuleTrustConfigError";
  }
}
