import { TestBed } from '@angular/core/testing';
import { RecentJobs } from './recent-jobs';

describe('RecentJobs', () => {
  beforeEach(() => localStorage.clear());

  it('lists the newest job first without duplicates', () => {
    const store = TestBed.inject(RecentJobs);
    store.add('a');
    store.add('b');
    store.add('a');

    expect(store.jobs().map(j => j.jobId)).toEqual(['a', 'b']);
  });

  it('keeps at most 10 jobs', () => {
    const store = TestBed.inject(RecentJobs);
    for (let i = 0; i < 12; i++) store.add(`job-${i}`);

    expect(store.jobs().length).toBe(10);
    expect(store.jobs()[0].jobId).toBe('job-11');
  });

  it('saves the list to localStorage', () => {
    TestBed.inject(RecentJobs).add('abc123');

    const saved = JSON.parse(localStorage.getItem('steprunner.recentJobs') ?? '[]');
    expect(saved[0].jobId).toBe('abc123');
  });
});