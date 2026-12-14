import { Component, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, catchError, exhaustMap, switchMap, take, takeWhile, tap, timer } from 'rxjs';
import { JobApi } from '../job-api';
import { JobStatus } from '../job.models';

const POLL_MS = 3000;
const MAX_POLLS = 100;    // about 5 minutes
const MAX_ATTEMPTS = 3;   // the worker moves a job to the poison queue after 3 failures

@Component({
  selector: 'app-job-status',
  imports: [RouterLink, DatePipe],
  templateUrl: './job-status.html',
  styleUrl: './job-status.css',
})
export class JobStatusView {
  private readonly api = inject(JobApi);

  /** Bound from the :jobId route parameter. */
  readonly jobId = input.required<string>();

  protected readonly status = signal<JobStatus | null>(null);
  protected readonly polling = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly maxAttempts = MAX_ATTEMPTS;

  constructor() {
    // Restart polling whenever the job ID changes
    toObservable(this.jobId).pipe(
      tap(() => {
        this.status.set(null);
        this.error.set(null);
        this.polling.set(true);
      }),
      switchMap(id => timer(0, POLL_MS).pipe(
        take(MAX_POLLS),
        exhaustMap(() => this.api.get(id)),
        takeWhile(s => !this.isFinal(s), true),
        tap({ complete: () => this.polling.set(false) }),
        catchError((err: HttpErrorResponse) => {
          this.error.set(`Couldn't load the job (${err.status || 'network error'}).`);
          this.polling.set(false);
          return EMPTY;
        }),
      )),
      takeUntilDestroyed(),
    ).subscribe(s => this.status.set(s));
  }

  private isFinal(s: JobStatus | null): boolean {
    return !!s && (s.status === 'Succeeded' || s.attempts.length >= MAX_ATTEMPTS);
  }
}