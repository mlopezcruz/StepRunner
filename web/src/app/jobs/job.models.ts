// Mirrors SubmitJobRequest in StepRunner.Api/Models.cs (JSON is camelCase)
export interface SubmitJobRequest {
  jobId?: string;
  stepsFile: string;
  startPage: string;
  credentialSecret?: string;
  variables: Record<string, string>;
}

export interface SubmitJobResponse {
  jobId: string;
  status: string;
}

// Mirrors the JobAttempt record
export interface JobAttempt {
  attempt: number;
  status: string;
  durationMs: number;
  error: string;
  timestamp: string | null;
}

export interface JobStatus {
  jobId: string;
  status: string;
  attempts: JobAttempt[];
}