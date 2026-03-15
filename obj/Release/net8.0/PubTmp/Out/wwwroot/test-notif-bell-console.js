// Notification Bell Diagnostic Test
// Copy and paste this into your browser console on http://localhost:5240/Customer/Orders

console.log('=== Notification Bell Diagnostic Test ===\n');

// 1. Check if elements exist
const bellBtn = document.getElementById('cuNotifBellBtn');
const dropdown = document.getElementById('cuNotifDropdown');
const container = document.getElementById('cuNotifContainer');
const badge = document.getElementById('cuNotifBadge');

console.log('1. Element Existence:');
console.log('   Bell button found:', !!bellBtn);
console.log('   Dropdown found:', !!dropdown);
console.log('   Container found:', !!container);
console.log('   Badge found:', !!badge);

if (!bellBtn || !dropdown) {
    console.error('   ❌ CRITICAL: Required elements not found!');
} else {
    console.log('   ✓ All required elements found\n');
}

// 2. Check button properties
if (bellBtn) {
    console.log('2. Bell Button Properties:');
    const btnStyle = window.getComputedStyle(bellBtn);
    console.log('   Display:', btnStyle.display);
    console.log('   Visibility:', btnStyle.visibility);
    console.log('   Opacity:', btnStyle.opacity);
    console.log('   Z-index:', btnStyle.zIndex);
    console.log('   Position:', btnStyle.position);
    console.log('   Pointer events:', btnStyle.pointerEvents);
    
    const rect = bellBtn.getBoundingClientRect();
    console.log('   Position: top=' + rect.top + ', left=' + rect.left);
    console.log('   Size: width=' + rect.width + ', height=' + rect.height);
    
    // Check for overlapping elements
    const centerX = rect.left + rect.width / 2;
    const centerY = rect.top + rect.height / 2;
    const elementAtCenter = document.elementFromPoint(centerX, centerY);
    
    console.log('   Element at center point:', elementAtCenter?.tagName, elementAtCenter?.id || '', elementAtCenter?.className || '');
    
    if (elementAtCenter !== bellBtn && !bellBtn.contains(elementAtCenter)) {
        console.warn('   ⚠️ WARNING: Another element is overlapping the bell button!');
        console.log('   Overlapping element:', elementAtCenter);
    } else {
        console.log('   ✓ No overlapping elements detected\n');
    }
}

// 3. Check dropdown properties
if (dropdown) {
    console.log('3. Dropdown Properties (before click):');
    console.log('   Inline display:', dropdown.style.display);
    const dropStyle = window.getComputedStyle(dropdown);
    console.log('   Computed display:', dropStyle.display);
    console.log('   Visibility:', dropStyle.visibility);
    console.log('   Opacity:', dropStyle.opacity);
    console.log('   Z-index:', dropStyle.zIndex);
    console.log('   Position:', dropStyle.position);
    console.log('   Top:', dropStyle.top);
    console.log('   Right:', dropStyle.right);
    
    const dropRect = dropdown.getBoundingClientRect();
    console.log('   Dimensions: width=' + dropRect.width + ', height=' + dropRect.height + '\n');
}

// 4. Check event listeners
console.log('4. Event Listeners:');
const listeners = getEventListeners ? getEventListeners(bellBtn) : null;
if (listeners) {
    console.log('   Click listeners on bell button:', listeners.click?.length || 0);
} else {
    console.log('   (getEventListeners not available in this browser)\n');
}

// 5. Test clicking the bell
console.log('5. Testing Bell Click:');
if (bellBtn && dropdown) {
    console.log('   Current dropdown display:', dropdown.style.display);
    console.log('   Clicking bell button...');
    
    bellBtn.click();
    
    setTimeout(() => {
        console.log('   After click - dropdown display:', dropdown.style.display);
        console.log('   After click - computed display:', window.getComputedStyle(dropdown).display);
        
        if (dropdown.style.display === 'block') {
            console.log('   ✓ SUCCESS: Dropdown appeared!');
        } else {
            console.error('   ❌ FAILURE: Dropdown did not appear');
            console.log('   Expected: display="block"');
            console.log('   Actual: display="' + dropdown.style.display + '"');
        }
        
        // Check if dropdown is visible in viewport
        const dropRect = dropdown.getBoundingClientRect();
        const isInViewport = (
            dropRect.top >= 0 &&
            dropRect.left >= 0 &&
            dropRect.bottom <= window.innerHeight &&
            dropRect.right <= window.innerWidth
        );
        console.log('   Dropdown in viewport:', isInViewport);
        if (!isInViewport) {
            console.warn('   ⚠️ Dropdown may be outside viewport bounds');
        }
    }, 100);
}

// 6. Check for JavaScript errors
console.log('\n6. Check Console for Errors:');
console.log('   (Look above for any red error messages)\n');

console.log('=== Test Complete ===');
console.log('If the dropdown did not appear, check:');
console.log('1. Are there any JavaScript errors in the console?');
console.log('2. Is the bell button being overlapped by another element?');
console.log('3. Is the DOMContentLoaded event firing properly?');
console.log('4. Are there any CSS conflicts affecting display?');
