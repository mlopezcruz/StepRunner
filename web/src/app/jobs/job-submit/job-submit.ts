import { Component, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormBuilder, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { JobApi } from '../job-api';
import { SubmitJobRequest } from '../job.models';
import { Router } from '@angular/router';
import { RecentJobs } from '../recent-jobs';
import { RecentJobsList } from '../recent-jobs-list/recent-jobs-list';

type VariableRow = FormGroup<{ key: FormControl<string>; value: FormControl<string> }>;

@Component({
  selector: 'app-job-submit',
  imports: [ReactiveFormsModule, RecentJobsList],
  templateUrl: './job-submit.html',
  styleUrl: './job-submit.css',
})
export class JobSubmit {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(JobApi);
  private readonly router = inject(Router);
  private readonly recent = inject(RecentJobs);

  protected readonly submitting = signal(false);
  protected readonly submittedJobId = signal<string | null>(null);
  protected readonly serverErrors = signal<string[]>([]);

  // Same rules as SubmitJobRequest.Validate() in the API
  protected readonly form = this.fb.group({
    jobId: ['', Validators.pattern(/^[a-zA-Z0-9-]{1,40}$/)],
    stepsFile: ['permit-steps.json', [Validators.required, Validators.pattern(/^[^\\/]+\.json$/i)]],
    startPage: ['permit-form.html', [Validators.required, Validators.pattern(/^[^\\/]+$/)]],
    credentialSecret: [''],
    variables: this.fb.array<VariableRow>([]),
  });
  
    constructor() {
    // Defaults that match testsite/permit-steps.json and permit-form.html
    this.addVariable('CarrierName', 'Acme Trucking');
    this.addVariable('State', 'FL');          // TX, FL or PA
    this.addVariable('PermitType', 'Oversize'); // Oversize, Overweight or Superload
  }

  protected get variables() {
    return this.form.controls.variables;
  }

  protected addVariable(key = '', value = ''): void {
    this.variables.push(this.fb.group({ key: [key, Validators.required], value: [value] }));
  }

  protected removeVariable(index: number): void {
    this.variables.removeAt(index);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const v = this.form.getRawValue();
    const request: SubmitJobRequest = {
      jobId: v.jobId || undefined,
      stepsFile: v.stepsFile,
      startPage: v.startPage,
      credentialSecret: v.credentialSecret || undefined,
      variables: Object.fromEntries(v.variables.map(r => [r.key, r.value])),
    };

    this.submitting.set(true);
    this.serverErrors.set([]);
    this.submittedJobId.set(null);

    this.api.submit(request).subscribe({
      next: res => {
		  this.recent.add(res.jobId);
		  this.router.navigate(['/status', res.jobId]);
		},
      error: (err: HttpErrorResponse) => {
        // A 400 from Results.ValidationProblem carries { errors: { field: [messages] } }
        const messages = err.status === 400 && err.error?.errors
          ? (Object.values(err.error.errors) as string[][]).flat()
          : [`Request failed (${err.status || 'network error'}).`];
        this.serverErrors.set(messages);
        this.submitting.set(false);
      },
    });
  }
}