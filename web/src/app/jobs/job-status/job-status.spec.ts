import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { JobApi } from '../job-api';
import { JobStatus } from '../job.models';
import { JobStatusView } from './job-status';

const succeeded: JobStatus = {
  jobId: 'abc123',
  status: 'Succeeded',
  attempts: [{ attempt: 1, status: 'Succeeded', durationMs: 3100, error: '', timestamp: null }],
};

describe('JobStatusView', () => {
  const api = { get: vi.fn() };

  async function render() {
    const fixture = TestBed.createComponent(JobStatusView);
    fixture.componentRef.setInput('jobId', 'abc123');
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  }

  async function advance(fixture: { detectChanges(): void }, ms: number) {
    await vi.advanceTimersByTimeAsync(ms);
    fixture.detectChanges();
  }

  beforeEach(() => {
    vi.useFakeTimers();
    api.get.mockReset();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: JobApi, useValue: api }],
    });
  });

  afterEach(() => vi.useRealTimers());

  it('shows Succeeded and stops polling', async () => {
    api.get.mockReturnValue(of(succeeded));
    const fixture = await render();

    await advance(fixture, 10_000);

    expect(fixture.nativeElement.textContent).toContain('Succeeded');
    expect(api.get).toHaveBeenCalledTimes(1);
  });

  it('keeps polling while the job is queued, then shows the result', async () => {
    api.get
      .mockReturnValueOnce(of(null))
      .mockReturnValueOnce(of(null))
      .mockReturnValue(of(succeeded));
    const fixture = await render();

    await advance(fixture, 0);
    expect(fixture.nativeElement.textContent).toContain('Queued');

    await advance(fixture, 6_000);
    expect(fixture.nativeElement.textContent).toContain('Succeeded');
    expect(api.get).toHaveBeenCalledTimes(3);
  });
});