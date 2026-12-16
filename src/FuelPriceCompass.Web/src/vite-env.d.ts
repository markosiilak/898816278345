/// <reference types="vite/client" />

interface ImportMetaEnv {
  // Optional: base URL of the API when it is not served from the same folder as the bundle.
  readonly VITE_API_BASE_URL?: string;
}
