import { Injectable, signal } from '@angular/core';

export interface RecentJob {
  jobId: string;
  submittedAt: string;
}

const STORAGE_KEY = 'steprunner.recentJobs';

/** Jobs submitted from this browser (the API has no list endpoint). */
@Injectable({ providedIn: 'root' })
export class RecentJobs {
  private readonly items = signal<RecentJob[]>(this.load());
  readonly jobs = this.items.asReadonly();

  add(jobId: string): void {
    const next = [
      { jobId, submittedAt: new Date().toISOString() },
      ...this.items().filter(j => j.jobId !== jobId),
    ].slice(0, 10);
    this.items.set(next);
    this.save(next);
  }

  private load(): RecentJob[] {
    try {
      return JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]');
    } catch {
      return [];
    }
  }

  private save(jobs: RecentJob[]): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(jobs));
    } catch {
      // Storage unavailable (private mode, etc.): keep the list in memory only
    }
  }
}