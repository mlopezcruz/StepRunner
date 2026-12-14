import { Routes } from '@angular/router';
import { JobSubmit } from './jobs/job-submit/job-submit';
import { JobStatusView } from './jobs/job-status/job-status';

export const routes: Routes = [
  { path: '', component: JobSubmit },
  { path: 'status/:jobId', component: JobStatusView },
];