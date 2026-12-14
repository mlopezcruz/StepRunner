import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, of, throwError } from 'rxjs';
import { JobStatus, SubmitJobRequest, SubmitJobResponse } from './job.models';

@Injectable({ providedIn: 'root' })
export class JobApi {
  private readonly http = inject(HttpClient);

  submit(request: SubmitJobRequest): Observable<SubmitJobResponse> {
    return this.http.post<SubmitJobResponse>('/jobs', request);
  }

  /** Returns null while the job has no results yet (the API answers 404 until the worker writes one). */
  get(jobId: string): Observable<JobStatus | null> {
    return this.http.get<JobStatus>(`/jobs/${encodeURIComponent(jobId)}`).pipe(
      catchError((err: HttpErrorResponse) =>
        err.status === 404 ? of(null) : throwError(() => err)),
    );
  }

  health(): Observable<{ status: string }> {
    return this.http.get<{ status: string }>('/health');
  }
}