import { Component, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { RecentJobs } from '../recent-jobs';

@Component({
  selector: 'app-recent-jobs-list',
  imports: [RouterLink, DatePipe],
  template: `
    @if (recent.jobs().length) {
      <h3>Recent jobs</h3>
      <ul>
        @for (job of recent.jobs(); track job.jobId) {
          <li>
            <a [routerLink]="['/status', job.jobId]">{{ job.jobId }}</a>
            <small> · {{ job.submittedAt | date: 'short' }}</small>
          </li>
        }
      </ul>
    }
  `,
})
export class RecentJobsList {
  protected readonly recent = inject(RecentJobs);
}