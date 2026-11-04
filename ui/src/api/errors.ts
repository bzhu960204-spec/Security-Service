export class ApiError extends Error {
  // tsconfig 开启了 erasableSyntaxOnly，不能使用构造函数参数属性
  readonly code: number;
  readonly correlationId: string | null;

  constructor(code: number, message: string, correlationId: string | null) {
    super(message);
    this.name = 'ApiError';
    this.code = code;
    this.correlationId = correlationId;
  }
}
