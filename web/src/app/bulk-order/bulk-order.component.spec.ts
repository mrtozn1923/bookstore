import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BulkOrderComponent } from './bulk-order.component';

describe('BulkOrderComponent', () => {
  let fixture: ComponentFixture<BulkOrderComponent>;

  function type(label: string, value: string): void {
    const field: HTMLInputElement = fixture.nativeElement.querySelector(`input[aria-label="${label}"]`);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  const summary = () => fixture.nativeElement.querySelector('p').textContent.trim();

  beforeEach(() => {
    fixture = TestBed.createComponent(BulkOrderComponent);
    fixture.detectChanges();
  });

  it('derives the box count from the copies', () => {
    type('Copies', '45');
    expect(summary()).toBe('45 copies in 3 boxes');
  });

  it('writes the copies when the box count is edited', () => {
    type('Boxes', '4');
    expect(summary()).toBe('80 copies in 4 boxes');
  });
});
