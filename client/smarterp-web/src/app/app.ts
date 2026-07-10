import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ThemeService } from './core/services/theme.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet],
  template: '<router-outlet />',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  // Constructed for its side effect: it reads the stored theme (or prefers-color-scheme) and
  // stamps data-theme on <html> before the first route renders. Injecting it here rather than
  // in the shell means the LOGIN page is themed too, which is the first thing anyone sees.
  private readonly theme = inject(ThemeService);
}
