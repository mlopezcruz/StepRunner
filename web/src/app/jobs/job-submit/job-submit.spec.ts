import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { JobApi } from '../job-api';
import { JobSubmit } from './job-submit';

describe('JobSubmit', () => {
  const api = { submit: vi.fn() };

  function render() {
    const fixture = TestBed.createComponent(JobSubmit);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;

    const type = (name: string, value: string) => {
      const input = el.querySelector<HTMLInputElement>(`input[formControlName="${name}"]`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
      input.dispatchEvent(new Event('blur'));
    };
    const submit = () => {
      el.querySelector('form')!.dispatchEvent(new Event('submit'));
      fixture.detectChanges();
    };
    return { fixture, el, type, submit };
  }

  beforeEach(() => {
    localStorage.clear();
    api.submit.mockReset();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: JobApi, useValue: api }],
    });
  });

  it('blocks a steps file with folders in it', () => {
    const { el, type, submit } = render();

    type('stepsFile', '../secrets.json');
    submit();

    expect(api.submit).not.toHaveBeenCalled();
    expect(el.textContent).toContain('Must be a .json file name with no folders.');
  });

  it('sends the default variables and opens the status page', () => {
    api.submit.mockReturnValue(of({ jobId: 'abc123', status: 'Queued' }));
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const { submit } = render();

    submit();

    expect(api.submit).toHaveBeenCalledWith(expect.objectContaining({
      stepsFile: 'permit-steps.json',
      variables: { CarrierName: 'Acme Trucking', State: 'FL', PermitType: 'Oversize' },
    }));
    expect(navigate).toHaveBeenCalledWith(['/status', 'abc123']);
  });

  it('shows validation errors returned by the API', () => {
    api.submit.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 400,
      error: { errors: { jobId: ['Job ID is already in use.'] } },
    })));
    const { el, submit } = render();

    submit();

    expect(el.textContent).toContain('Job ID is already in use.');
  });
});